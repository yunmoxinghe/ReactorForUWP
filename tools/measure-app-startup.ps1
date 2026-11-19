# 测量已安装的 UWP 模板应用端到端启动耗时（activate -> 可见窗口）。
# 口径与 samples/run-ReactorGallery.ps1 的 END_TO_END 完全一致，便于直接对比。
# 参数化包名/进程名，用同一份脚本测两个应用，避免口径漂移。
param(
    [int]$Runs = 4,
    [string]$PackageName = '28AE62C8.FurryXiyi.UWPTemplate',
    [string]$ProcessName = 'UWPTemplate'
)

$ErrorActionPreference = 'Stop'

Add-Type -Namespace Win32Template -Name Launcher -MemberDefinition @'
[ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IApplicationActivationManager {
    int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
        [MarshalAs(UnmanagedType.LPWStr)] string arguments, int activateOptions, out uint processId);
    int ActivateForFile([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
        IntPtr itemArray, [MarshalAs(UnmanagedType.LPWStr)] string verb, out uint processId);
    int ActivateForProtocol([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
        IntPtr itemArray, out uint processId);
}
[ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
class ApplicationActivationManager {}

public static string Activate(string aumid) {
    var mgr = (IApplicationActivationManager)new ApplicationActivationManager();
    uint pid;
    try {
        int hr = mgr.ActivateApplication(aumid, null, 0, out pid);
        return string.Format("hr=0x{0:X8} pid={1}", hr, pid);
    } catch (System.Runtime.InteropServices.COMException ex) {
        return string.Format("hr=0x{0:X8} pid=0 ({1})", ex.ErrorCode, ex.Message);
    }
}

public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
[DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
[DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder s, int max);
[DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder s, int max);
'@

$pkg = Get-AppxPackage -Name $PackageName -ErrorAction SilentlyContinue
if (-not $pkg) { throw "找不到包 $PackageName" }
$aumid = "$($pkg.PackageFamilyName)!App"
Write-Host "AUMID = $aumid"
Write-Host "Package = $($pkg.PackageFullName)"

$results = @()
for ($i = 1; $i -le $Runs; $i++) {
    Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500

    $global:tplPid = [uint32]0
    $global:tplFound = $false
    $global:tplClass = ''
    $enumCb = [Win32Template.Launcher+EnumWindowsProc]{
        param([IntPtr]$hWnd, [IntPtr]$lParam)
        [uint32]$winPid = 0
        [void][Win32Template.Launcher]::GetWindowThreadProcessId($hWnd, [ref]$winPid)
        if ($winPid -eq $global:tplPid -and [Win32Template.Launcher]::IsWindowVisible($hWnd)) {
            $sb = New-Object System.Text.StringBuilder 256
            [void][Win32Template.Launcher]::GetClassName($hWnd, $sb, 256)
            $tb = New-Object System.Text.StringBuilder 256
            [void][Win32Template.Launcher]::GetWindowText($hWnd, $tb, 256)
            $global:tplClass = "$($sb.ToString()) | $($tb.ToString())"
            $global:tplFound = $true
            return $false
        }
        return $true
    }

    $poll = [Diagnostics.Stopwatch]::StartNew()
    $res = [Win32Template.Launcher]::Activate($aumid)
    $callMs = $poll.ElapsedMilliseconds
    if ($res -match 'pid=(\d+)') { $global:tplPid = [uint32]$Matches[1] }
    while (-not $global:tplFound -and $poll.ElapsedMilliseconds -lt 15000 -and $global:tplPid -gt 0) {
        [void][Win32Template.Launcher]::EnumWindows($enumCb, [IntPtr]::Zero)
        if (-not $global:tplFound) { Start-Sleep -Milliseconds 5 }
    }
    $totalMs = $poll.ElapsedMilliseconds
    $status = if ($global:tplFound) { 'VISIBLE' } else { 'TIMEOUT' }
    $results += $totalMs
    Write-Host ("run {0}: activate->visible={1}ms  call={2}ms  {3}  {4}  [{5}]" -f `
        $i, $totalMs, $callMs, $res, $status, $global:tplClass)
    Start-Sleep -Milliseconds 600
}
$avg = ($results | Measure-Object -Average).Average
Write-Host ("$PackageName average={0:N0}ms min={1} max={2} over {3} runs" -f `
    $avg, ($results | Measure-Object -Minimum).Minimum, ($results | Measure-Object -Maximum).Maximum, $Runs)
