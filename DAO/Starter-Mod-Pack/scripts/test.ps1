param(
    [string]$DotnetPath = "",
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$Benchmark,
    [string]$Filter = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Resolve-Dotnet([string]$candidate) {
    if ($candidate -and (Test-Path -LiteralPath $candidate)) { return (Resolve-Path -LiteralPath $candidate).Path }
    $known = Join-Path $env:USERPROFILE ".dotnet9\dotnet.exe"
    if (Test-Path -LiteralPath $known) { return $known }
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw "找不到 dotnet。请安装 .NET 9 SDK，或传 -DotnetPath。"
}

$dotnet = Resolve-Dotnet $DotnetPath
& $dotnet build (Join-Path $root "DaoModManager.sln") -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw "构建失败" }

$tests = Join-Path $root "tests\DaoModManager.Tests\bin\$Configuration\net9.0-windows\DaoModManager.Tests.exe"
if (-not (Test-Path -LiteralPath $tests)) { throw "找不到测试程序：$tests" }
$args = @()
if ($Benchmark) { $args += "--benchmark" }
if ($Filter) { $args += "--filter=$Filter" }
New-Item -ItemType Directory -Force -Path (Join-Path $root "tests\results") | Out-Null
$oldPreference = $ErrorActionPreference
$ErrorActionPreference = "Continue"
& $tests @args 2>&1 | Tee-Object -FilePath (Join-Path $root "tests\results\test-console.log")
$code = $LASTEXITCODE
$ErrorActionPreference = $oldPreference
exit $code
