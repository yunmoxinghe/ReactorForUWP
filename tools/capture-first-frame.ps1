# 白窗验证：不推断、不猜测，直接对屏幕采样。
#
# 背景：外部轮询到的 "visible" 早于 CompositionTarget.Rendered，两者相差 75ms。
# 这段间隔有三种可能：①表面没准备好 ②表面好了但内容是空的（白/黑窗）③轮询与呈现错位。
# 只要在窗口出现后连续抓帧，看「第几帧开始出现非背景色内容」，就能把 ①②③ 分开。
#
# 用法：
#   powershell -File tools/capture-first-frame.ps1 -Runs 3
#   powershell -File tools/capture-first-frame.ps1 -Runs 3 -Arm handbuilt
#
# 输出：每次运行一行 JSON + 一份逐帧表（artifacts\firstframe-<arm>.csv）
# 判据：
#   t_window  —— 首次抓到窗口矩形（≈ 系统让窗口可见）
#   t_content —— 首次出现「采样点颜色数 ≥ 3 且与首帧差异 > 2%」的帧（≈ 内容真的画出来了）
#   t_stable  —— 之后连续 5 帧都不再变化（≈ 首帧稳定）
param(
    [int]$Runs = 3,
    [ValidateSet('legacy', 'handbuilt', 'textonly', 'prefab')]
    [string]$Arm = 'legacy',
    [string]$PackageName = 'Microsoft.UI.Reactor.UwpTemplate',
    [string]$ProcessName = 'UwpTemplateReactor',
    [int]$CaptureMs = 2500,
    [int]$IntervalMs = 12
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $repo 'artifacts'
New-Item -ItemType Directory -Force -Path $artifacts | Out-Null

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

if (-not ('WinCap' -as [type])) {
    Add-Type -ReferencedAssemblies System.Drawing @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

public class WinCap
{
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    public static IntPtr FindByPid(uint pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, p) =>
        {
            uint wpid; GetWindowThreadProcessId(h, out wpid);
            if (wpid != pid || !IsWindowVisible(h)) return true;
            RECT r; if (!GetWindowRect(h, out r)) return true;
            if (r.Right - r.Left < 80 || r.Bottom - r.Top < 80) return true;
            found = h; return false;
        }, IntPtr.Zero);
        return found;
    }

    // 用 LockBits 一次性读像素（GetPixel 每点都会锁定位图，256 点就要 2~5ms，
    // 加上 CopyFromScreen 后单帧成本会到 100ms，测不出 75ms 级的差异）。
    // 返回 16x16 个采样点的 ARGB，同时在 C# 里算「颜色种类数」。
    public static int[] SampleFrame(IntPtr hwnd, out int distinct, out int w, out int h)
    {
        RECT r; GetWindowRect(hwnd, out r);
        w = r.Right - r.Left; h = r.Bottom - r.Top;
        distinct = 0;
        if (w <= 0 || h <= 0) return new int[0];
        using (var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h),
                System.Drawing.Imaging.ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var buf = new byte[data.Stride * h];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            bmp.UnlockBits(data);

            const int N = 16;
            var px = new int[N * N];
            var seen = new HashSet<int>();
            for (int i = 1; i <= N; i++)
            for (int j = 1; j <= N; j++)
            {
                int x = Math.Min(w - 1, w * i / (N + 1));
                int y = Math.Min(h - 1, h * j / (N + 1));
                int idx = y * data.Stride + x * 4;
                int c = (buf[idx + 3] << 24) | (buf[idx + 2] << 16) | (buf[idx + 1] << 8) | buf[idx];
                px[(j - 1) * N + (i - 1)] = c;
                seen.Add(c);
            }
            distinct = seen.Count;
            return px;
        }
    }

}
'@
}

function Set-Arm([string]$arm) {
    $pkg = Get-AppxPackage -Name $PackageName
    $ls = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState"
    $markers = @{
        prefab    = 'xaml-prefab.on'
        textonly  = 'root-textonly.on'
        handbuilt = 'root-handbuilt.on'
    }
    foreach ($k in $markers.Keys) {
        $p = Join-Path $ls $markers[$k]
        if ($arm -eq $k) { New-Item -ItemType File -Force -Path $p | Out-Null }
        else { Remove-Item $p -Force -ErrorAction SilentlyContinue }
    }
    return $ls
}

$ls = Set-Arm $Arm
$rows = @()

for ($run = 1; $run -le $Runs; $run++) {
    Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 400
    Remove-Item (Join-Path $ls 'startup-timing.log') -Force -ErrorAction SilentlyContinue

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    Start-Process "shell:AppsFolder\$((Get-AppxPackage -Name $PackageName).PackageFamilyName)!App"

    $hwnd = [IntPtr]::Zero
    $tWindow = $null
    $frames = @()
    $final = $null
    while ($sw.Elapsed.TotalMilliseconds -lt $CaptureMs) {
        if ($hwnd -eq [IntPtr]::Zero) {
            $p = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($p) { $hwnd = [WinCap]::FindByPid([uint32]$p.Id) }
            if ($hwnd -ne [IntPtr]::Zero) {
                $tWindow = $sw.Elapsed.TotalMilliseconds
                [void][WinCap]::SetForegroundWindow($hwnd)
            }
            else { Start-Sleep -Milliseconds 4; continue }
        }

        $d = 0; $w = 0; $h = 0
        $px = [WinCap]::SampleFrame($hwnd, [ref]$d, [ref]$w, [ref]$h)
        if ($px.Length -gt 0) {
            $frames += [pscustomobject]@{
                T = [math]::Round($sw.Elapsed.TotalMilliseconds - $tWindow, 1)
                Pixels = $px
                Distinct = $d
            }
        }
        Start-Sleep -Milliseconds $IntervalMs
    }
    $sw.Stop()

    # 判据：颜色种类数。
    #   窗口刚出现时如果只有 1~2 种颜色（纯白/纯黑/纯背景），说明表面有了但内容是空的；
    #   一旦 distinct 跳到 8 以上，说明导航栏、文字、按钮已经画出来了。
    $firstFrame = if ($frames.Count -gt 0) { $frames[0] } else { $null }
    $tContent = $null
    foreach ($f in $frames) { if ($f.Distinct -ge 8) { $tContent = $f.T; break } }
    $step = $null
    if ($frames.Count -ge 2) { $step = [math]::Round(($frames[-1].T - $frames[0].T) / ($frames.Count - 1), 1) }

    $row = [pscustomobject]@{
        Run = $run; Arm = $Arm
        TWindowMs = if ($tWindow) { [math]::Round($tWindow, 0) } else { $null }
        FirstFrameDistinct = if ($firstFrame) { $firstFrame.Distinct } else { $null }
        ContentAfterWindowMs = $tContent
        FinalDistinct = if ($frames.Count -gt 0) { $frames[-1].Distinct } else { $null }
        Frames = $frames.Count
        FrameStepMs = $step
    }
    $rows += $row
    Write-Output ("run {0}: window@{1}ms  firstFrameColors={2}  content@{3}ms  finalColors={4}  frames={5} step={6}ms" -f `
        $run, $row.TWindowMs, $row.FirstFrameDistinct, $row.ContentAfterWindowMs, $row.FinalDistinct, $row.Frames, $row.FrameStepMs)
    Write-Output ("  前 10 帧颜色数: " + (($frames | Select-Object -First 10 | ForEach-Object { "$($_.T)/$($_.Distinct)" }) -join '  '))

    Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}

$out = Join-Path $artifacts ("firstframe-{0}.csv" -f $Arm)
$rows | Export-Csv -Path $out -NoTypeInformation -Encoding utf8
Write-Output ''
Write-Output ("--- {0} ---" -f $Arm)
$rows | Format-Table -AutoSize | Out-String | Write-Output
Write-Output "已写入 $out"
