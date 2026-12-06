param(
    [string]$DotnetPath = "",
    [switch]$SkipTests,
    [switch]$IncludeBenchmark,
    [switch]$SkipSourceZip
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$version = "1.1.0"
$release = Join-Path $root "release"
$portable = Join-Path $release "portable"
$zipPath = Join-Path $release "DAO_Mod_Manager_${version}_win-x64_portable.zip"
$sourceZip = Join-Path $release "DAO_Mod_Manager_${version}_source.zip"
$seven = Join-Path $root "third_party\7zip\7z.exe"

function Resolve-Dotnet([string]$candidate) {
    if ($candidate -and (Test-Path -LiteralPath $candidate)) { return (Resolve-Path -LiteralPath $candidate).Path }
    $known = Join-Path $env:USERPROFILE ".dotnet9\dotnet.exe"
    if (Test-Path -LiteralPath $known) { return $known }
    $programFiles = Join-Path $env:ProgramFiles "dotnet\dotnet.exe"
    if (Test-Path -LiteralPath $programFiles) { return $programFiles }
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw "找不到 dotnet。请安装 .NET 9 SDK，或传 -DotnetPath。"
}

$dotnet = Resolve-Dotnet $DotnetPath
Write-Host "dotnet: $dotnet"
& $dotnet --version

New-Item -ItemType Directory -Force -Path $release | Out-Null
if (Test-Path -LiteralPath $portable) { Remove-Item -LiteralPath $portable -Recurse -Force }
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
New-Item -ItemType Directory -Force -Path $portable | Out-Null

Write-Host "`n=== Build Release ===" -ForegroundColor Cyan
& $dotnet build (Join-Path $root "DaoModManager.sln") -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw "Release build failed." }

if (-not $SkipTests) {
    Write-Host "`n=== Acceptance tests ===" -ForegroundColor Cyan
    $tests = Join-Path $root "tests\DaoModManager.Tests\bin\Release\net9.0-windows\DaoModManager.Tests.exe"
    if (-not (Test-Path -LiteralPath $tests)) { throw "找不到测试运行器：$tests" }
    $testArgs = @()
    if ($IncludeBenchmark) { $testArgs += "--benchmark" }
    & $tests @testArgs
    if ($LASTEXITCODE -ne 0) { throw "Acceptance tests failed." }
}

Write-Host "`n=== Publish self-contained win-x64 ===" -ForegroundColor Cyan
& $dotnet publish (Join-Path $root "src\DaoModManager.App\DaoModManager.App.csproj") `
    -c Release -r win-x64 --self-contained true `
    -p:DebugType=None -p:DebugSymbols=false -p:PublishSingleFile=false `
    -o $portable --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

if (-not (Test-Path -LiteralPath (Join-Path $portable "DaoModManager.exe"))) {
    throw "发布目录缺少 DaoModManager.exe"
}
if (-not (Test-Path -LiteralPath (Join-Path $portable "third_party\7zip\7z.exe"))) {
    throw "发布目录缺少随包 7-Zip"
}

Copy-Item -LiteralPath (Join-Path $root "README.md") -Destination (Join-Path $portable "README.md") -Force
Copy-Item -LiteralPath (Join-Path $root "LICENSES") -Destination (Join-Path $portable "LICENSES") -Recurse -Force
if (Test-Path -LiteralPath (Join-Path $root "docs")) {
    Copy-Item -LiteralPath (Join-Path $root "docs") -Destination (Join-Path $portable "docs") -Recurse -Force
}
$testResults = Join-Path $root "tests\results"
if (Test-Path -LiteralPath $testResults) {
    $portableResults = Join-Path $portable "tests\results"
    New-Item -ItemType Directory -Force -Path $portableResults | Out-Null
    Copy-Item -Path (Join-Path $testResults "*") -Destination $portableResults -Recurse -Force
}
$startHere = @"
《龙腾世纪：起源》中文模组管理器 1.1.0
Windows 10/11 x64 · Steam 终极版（App ID 47810）· 本篇与《觉醒》

1. 双击 DaoModManager.exe。
2. 首页确认游戏目录与 BioWare 用户目录；首次无用户目录时先启动一次游戏。
3. 在“模组”导入原包，或在“整合包”导入清单版／离线版。
4. 选择玩法组件与语言，查看新增/覆盖/移除和冲突，确认一次应用。
5. 安装完成页可打开你确认的 FtG 配置器、设置自动高亮/自动前进或启动游戏。
6. 应用前覆盖会备份；可在“历史与设置”撤销。崩溃后重启先恢复。

界面可在“历史与设置 → 界面语言”切换简体中文/English，重启保留；
切换界面不会改变游戏汉化、混合字体、组件选择或当前预览计划。

本发布为 .NET 9 self-contained win-x64，无需玩家预装 .NET。
7z/RAR 使用随包 7-Zip 25.01；ZIP/DAZIP 使用标准库。
FtG 字号预设只记录推荐值（NPC 字幕 24 / 玩家选项 20）；在没有真实 FtG 2.1
版本与 Config 写入位置验证时，仅提供打开配置器或手动指引，不自动写 Config。
4GB/LAA 是默认关闭的独立高级选项；无 LAA-F 实机证据时只显示指引，自动写入关闭。
真实游戏内验证仍为“实机待验”，见 docs/ACCEPTANCE_RESULTS.md。

不包含游戏程序、DLC、存档、第三方模组原包或许可未确认的汉化，也不自动运行整合包内程序。
"@
Set-Content -LiteralPath (Join-Path $portable "START_HERE.txt") -Value $startHere -Encoding utf8
Set-Content -LiteralPath (Join-Path $portable "VERSION.txt") -Value "1.1.0`nUI: WinForms / .NET 9 self-contained win-x64; zh-CN/en-US resource toggle`n7-Zip: 25.01`nFtG preset: guidance-only until a real FtG 2.1 Config adapter is verified`nLAA tool: not bundled; guidance-only unless LAA-F evidence exists`n" -Encoding utf8

Write-Host "`n=== Portable smoke test ===" -ForegroundColor Cyan
$marker = Join-Path $root "tests\results\portable-smoke.txt"
if (Test-Path -LiteralPath $marker) { Remove-Item -LiteralPath $marker -Force }
$env:DAOMM_SMOKE_MARKER = $marker
$ui = Start-Process -FilePath (Join-Path $portable "DaoModManager.exe") `
    -ArgumentList "--smoke-test" -WorkingDirectory $portable -PassThru
if (-not $ui.WaitForExit(30000)) {
    try { $ui.Kill($true) } catch {}
    throw "便携发布 UI 启动超时"
}
if ($ui.ExitCode -ne 0) { throw "便携发布 UI 退出码 $($ui.ExitCode)" }
if (-not (Test-Path -LiteralPath $marker) -or -not (Get-Content -LiteralPath $marker -Raw).StartsWith("UI_OK")) {
    throw "便携发布 UI 未产生成功标记"
}
Write-Host "UI smoke: OK" -ForegroundColor Green
Remove-Item Env:\DAOMM_SMOKE_MARKER -ErrorAction SilentlyContinue

Write-Host "`n=== Create portable ZIP ===" -ForegroundColor Cyan
Push-Location $portable
try {
    & $seven a -tzip -mx=7 -mmt=on $zipPath "*" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "7-Zip 便携 ZIP 创建失败" }
}
finally { Pop-Location }
$zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath (Join-Path $release "SHA256SUMS.txt") `
    -Value "$zipHash  $(Split-Path -Leaf $zipPath)" -Encoding ascii
Write-Host "portable ZIP: $zipPath" -ForegroundColor Green
Write-Host "SHA-256: $zipHash" -ForegroundColor Green

if (-not $SkipSourceZip) {
    Write-Host "`n=== Create source ZIP ===" -ForegroundColor Cyan
    if (Test-Path -LiteralPath $sourceZip) { Remove-Item -LiteralPath $sourceZip -Force }
    & $seven a -tzip -mx=7 -mmt=on $sourceZip "." `
        "-xr!bin" "-xr!obj" "-xr!release" "-xr!.git" "-xr!.vs" `
        "-x!tests/results/*.png" "-x!*.user" "-x!*.suo" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "源码 ZIP 创建失败" }
    $srcHash = (Get-FileHash -LiteralPath $sourceZip -Algorithm SHA256).Hash.ToLowerInvariant()
    Add-Content -LiteralPath (Join-Path $release "SHA256SUMS.txt") `
        -Value "$srcHash  $(Split-Path -Leaf $sourceZip)" -Encoding ascii
    Write-Host "source ZIP: $sourceZip" -ForegroundColor Green
    Write-Host "SHA-256: $srcHash" -ForegroundColor Green
}

Write-Host "`n完成。发布目录: $portable" -ForegroundColor Green
