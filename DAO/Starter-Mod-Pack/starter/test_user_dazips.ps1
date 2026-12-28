[Console]::OutputEncoding = [Text.Encoding]::UTF8
# Isolated test: a "new player" imports their own DAZIPs on top of an existing install.
# Never touches the real game. Results go to logs\dazip\.
$root = Split-Path -Parent $PSScriptRoot
$starter = Join-Path $PSScriptRoot "DAO_Starter_0.2.0"
$cli = Join-Path $root "src\DaoModManager.Cli\bin\Release\net9.0-windows\dao-mm-cli.exe"
$seven = Join-Path $root "third_party\7zip\7z.exe"
$log = Join-Path $PSScriptRoot "logs\dazip"
New-Item -ItemType Directory -Force -Path $log | Out-Null
$ErrorActionPreference='Stop'
$t = Join-Path $PSScriptRoot ("_dztest-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $t | Out-Null
Copy-Item (Join-Path $root "tests\fixtures\samples\base\GAME") (Join-Path $t "GAME") -Recurse
Copy-Item (Join-Path $root "tests\fixtures\samples\base\USER") (Join-Path $t "USER") -Recurse
$override = Join-Path $t "USER\packages\core\override"
# Move only the copied fixture's manual folders out of the game tree.
$stash = New-Item -Type Directory -Path (Join-Path $t 'fixture-folders')
foreach ($dir in (Get-ChildItem -LiteralPath $override -Directory)) {
    if ($dir.LinkType -or $dir.Parent.FullName -ne $override) { throw 'Unexpected fixture' }
    Move-Item -LiteralPath $dir.FullName -Destination $stash.FullName
}
$g = Join-Path $t "GAME"; $u = Join-Path $t "USER"; $data = Join-Path $t "data"
$sum = Join-Path $log "summary.txt"
"== baseline: install Dain bug fixes + Mer_Storage from the pack payload ==" | Out-File $sum -Encoding utf8
& $cli plan --source (Join-Path $starter "payload\Dains-Fixes-Bug-Fixes.zip") --source (Join-Path $starter "payload\Mer_Storage v 1.1.dazip") --game $g --user $u --data-root $data --archive-tool $seven --out (Join-Path $t "base.json") --json *> (Join-Path $log "base-plan.json")
if ($LASTEXITCODE) { throw "Baseline plan failed" }
"base-plan=$LASTEXITCODE" | Out-File $sum -Append -Encoding utf8
& $cli apply --plan (Join-Path $t "base.json") --game $g --user $u --data-root $data --json *> (Join-Path $log "base-apply.json")
if ($LASTEXITCODE) { throw "Baseline install failed" }
function Get-DeploymentSnapshot {
    $rows = foreach($folder in @($g,$u)) {
        foreach($file in (Get-ChildItem -LiteralPath $folder -File -Recurse -Force | Sort-Object FullName)) {
            $file.FullName.Substring($t.Length) + "=" + (Get-FileHash -LiteralPath $file.FullName).Hash
        }
    }
    return $rows -join "|"
}
"base-apply=$LASTEXITCODE" | Out-File $sum -Append -Encoding utf8

$cases = @(Get-ChildItem (Join-Path $PSScriptRoot "_dazip_cases") -Filter *.dazip | Sort-Object Name)
# The player's real DAZIPs, imported directly (Mer_Storage is already installed: should be a no-op).
$cases += Get-ChildItem (Join-Path $starter "payload") -Filter *.dazip | Sort-Object Name
foreach ($c in $cases) {
    $n = [IO.Path]::GetFileNameWithoutExtension($c.Name) -replace '[^A-Za-z0-9_-]', '_'
    $before = Get-DeploymentSnapshot
    $historyBefore = & $cli history --data-root $data --json | Out-String
    if ($LASTEXITCODE) {throw "history failed"}
    $p = Join-Path $t "$n.json"
    & $cli plan --source $c.FullName --game $g --user $u --data-root $data --archive-tool $seven --out $p --json *> (Join-Path $log "$n-plan.json")
    $pe = $LASTEXITCODE
    $line = "$($c.Name): plan=$pe"
    if ($pe -eq 0 -and (Test-Path $p)) {
        & $cli apply --plan $p --game $g --user $u --data-root $data --json *> (Join-Path $log "$n-apply.json")
        $ae = $LASTEXITCODE
        $line += " apply=$ae"
        if ($ae -ne 0) { throw "$n apply failed $ae" }
        $receipt = Get-Content -LiteralPath (Join-Path $log "$n-apply.json") -Raw -Encoding utf8 | ConvertFrom-Json
        if ($receipt.transactionId) {
            & $cli undo --transaction $receipt.transactionId --game $g --user $u --data-root $data --json *> (Join-Path $log "$n-undo.json")
            if ($LASTEXITCODE) {throw "$n undo failed"}
            $line += " undo=0"
        } else {
            $historyAfter = & $cli history --data-root $data --json | Out-String
            if ($LASTEXITCODE -or $historyAfter -cne $historyBefore) {throw "$n no-op changed history"}
            $line += " no-op history=identical"
        }
    }
    $negative = $n -match '^(02_|03_|06_|08_)'
    if (($negative -and $pe -ne 3) -or (!$negative -and ($pe -ne 0 -or !(Test-Path -LiteralPath $p)))) {throw "$n unexpected plan result $pe"}
    if ($n -eq "02_with_dll" -and !(Select-String -LiteralPath (Join-Path $log "$n-plan.json") -Pattern 'DAZIP_EXECUTABLE' -Quiet)) {throw "missing DAZIP gate"}
    if ((Get-DeploymentSnapshot) -cne $before) {throw "$n did not restore baseline"}
    $line += " files=identical"
    $line | Out-File $sum -Append -Encoding utf8
}
"== done ==" | Out-File $sum -Append -Encoding utf8
