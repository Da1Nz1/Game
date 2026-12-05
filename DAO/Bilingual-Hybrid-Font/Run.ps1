param([ValidateSet('install','uninstall')][string]$Action='install')
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$env:PYTHONIOENCODING = 'utf-8'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$cache = Join-Path $env:LOCALAPPDATA 'DAO-Hybrid-Font\downloads'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('DAO-Hybrid-' + [guid]::NewGuid().ToString('N'))
$code=1
function Get-VerifiedDownload($Url,$Path,$Hash) {
    if ((Test-Path -LiteralPath $Path) -and ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -eq $Hash)) { return }
    $part = $Path + '.part-' + [guid]::NewGuid().ToString('N')
    try {
        Write-Host ('Downloading / 正在下载: ' + $Url)
        Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $part
        if ((Get-FileHash -LiteralPath $part -Algorithm SHA256).Hash -ne $Hash) { throw 'Download hash mismatch / 下载校验失败' }
        Move-Item -LiteralPath $part -Destination $Path -Force
    } finally { if (Test-Path -LiteralPath $part) { Remove-Item -LiteralPath $part -Force } }
}
try {
    if (-not [Environment]::Is64BitOperatingSystem) { throw 'Windows x64 is required / 需要 64 位 Windows' }
    if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64' -or $env:PROCESSOR_ARCHITEW6432 -eq 'ARM64') { throw 'Windows ARM64 has not been tested / 暂不支持 ARM64' }
    if (Get-Process -Name DAOrigins -ErrorAction SilentlyContinue) { throw 'Close DAO first / 请先退出游戏' }
    New-Item -ItemType Directory -Force -Path $cache,$tmp | Out-Null
    $runtime=Join-Path $cache 'python-3.13.17-embed-amd64.zip'
    $rh='9e35319bffedab8b36ad44d8f377cb4f1733bcec257a0b6d04d94f01486ddb38'
    Write-Host 'Using a private portable runtime; no system Python install. / 使用便携运行环境，不安装系统 Python。'
    Get-VerifiedDownload 'https://www.python.org/ftp/python/3.13.17/python-3.13.17-embed-amd64.zip' $runtime $rh
    $py=Join-Path $tmp 'python'; Expand-Archive -LiteralPath $runtime -DestinationPath $py
    $ready='56adcf89b3f7bfc9175d24068aaa10ffbd9a908ddcbfddff93da52b3ccd160d3'
    $payload=@( (Join-Path $PSScriptRoot 'payload\fonts_en-us.gfx'), (Join-Path $PSScriptRoot 'fonts_en-us.gfx') ) | Where-Object { (Test-Path -LiteralPath $_ -PathType Leaf) -and ((Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash -eq $ready) } | Select-Object -First 1
    if ($Action -eq 'install' -and -not $payload) {
        $wheelName='fonttools-4.65.0-py3-none-any.whl'
        $wheel=Join-Path $cache $wheelName
        $meta=Invoke-RestMethod -Uri 'https://pypi.org/pypi/fonttools/4.65.0/json' -UseBasicParsing
        $asset=@($meta.urls | Where-Object {$_.filename -eq $wheelName})
        if ($asset.Count -ne 1 -or ([Uri]$asset[0].url).Host -ne 'files.pythonhosted.org' -or ([Uri]$asset[0].url).Scheme -ne 'https' -or $asset[0].digests.sha256 -notmatch '^[0-9a-f]{64}$') { throw 'Invalid official wheel metadata / 官方依赖信息异常' }
        Get-VerifiedDownload $asset[0].url $wheel $asset[0].digests.sha256
        $site=Join-Path $py 'site-packages'; $wzip=Join-Path $tmp 'wheel.zip'; Copy-Item -LiteralPath $wheel -Destination $wzip
        Expand-Archive -LiteralPath $wzip -DestinationPath $site
        Add-Content -LiteralPath (Join-Path $py 'python313._pth') -Value 'site-packages' -Encoding ASCII
    }
    & (Join-Path $py 'python.exe') -X utf8 (Join-Path $PSScriptRoot 'installer.py') $Action
    $code=$LASTEXITCODE
} catch { Write-Host ('ERROR / 错误: ' + $_.Exception.Message) -ForegroundColor Red; $code=1 }
finally { if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force -Recurse -ErrorAction SilentlyContinue } }
exit $code
