# 兼容入口 —— 实现已迁到 src/Reactor/build/Reactor.UwpLayout.ps1。
#
# 原先这里放着 PRI 生成的唯一实现，部署脚本 dot-source 它来用。自从 build 阶段
# （src/Reactor/build/Reactor.UwpLayout.targets）接管了「清单 + 资源 + PRI」，
# 实现就必须跟着进 src/Reactor/build —— 那里是 NuGet 包内也会有的位置，包消费方
# 与仓库内消费方共用同一份，不会再出现两套形状。
#
# 这个文件只做转发，保留 New-AppPriResources / Update-UwpAppLayout 两个函数名，
# 让旧的调用方（A/B 开关需要重建 PRI 时）继续可用。
. (Join-Path $PSScriptRoot '..\src\Reactor\build\Reactor.UwpLayout.ps1')
