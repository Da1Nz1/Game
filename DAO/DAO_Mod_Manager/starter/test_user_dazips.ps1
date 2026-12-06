[Console]::OutputEncoding = [Text.Encoding]::UTF8
# Isolated test: a "new player" imports their own DAZIPs on top of an existing install.
# Never touches the real game. Results go to logs\dazip\.
$root = Split-Path -Parent $PSScriptRoot
$starter = Join-Path $PSScriptRoot "DAO_Starter_0.2.0"
$cli = Join-Path $root "src\DaoModManager.Cli\bin\Release\net9.0-windows\dao-mm-cli.exe"
$seven = Join-Path $root "third_party\7zip\7z.exe"
$log = Join-Path $PSScriptRoot "logs\dazip"
New-Item -ItemType Directory -Force -Path $log | Out-Null
$t = Join-Path $PSScriptRoot "_dztest"
if (Test-Path $t) { Remove-Item $t -Recurse -Force }
New-Item -ItemType Directory -Force -Path $t | Out-Null
Copy-Item (Join-Path $root "tests\fixtures\samples\base\GAME") (Join-Path $t "GAME") -Recurse
Copy-Item (Join-Path $root "tests\fixtures\samples\base\USER") (Join-Path $t "USER") -Recurse
Get-ChildItem (Join-Path $t "USER\packages\core\override") -Directory -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
$g = Join-Path $t "GAME"; $u = Join-Path $t "USER"; $data = Join-Path $t "data"
$sum = Join-Path $log "summary.txt"
"== baseline: install Dain bug fixes + Mer_Storage from the pack payload ==" | Out-File $sum -Encoding utf8
& $cli plan --source (Join-Path $starter "payload\Dains-Fixes-Bug-Fixes.zip") --source (Join-Path $starter "payload\Mer_Storage v 1.1.dazip") --game $g --user $u --data-root $data --archive-tool $seven --out (Join-Path $t "base.json") --json *> (Join-Path $log "base-plan.json")
"base-plan=$LASTEXITCODE" | Out-File $sum -Append -Encoding utf8
& $cli apply --plan (Join-Path $t "base.json") --game $g --user $u --data-root $data --json *> (Join-Path $log "base-apply.json")
"base-apply=$LASTEXITCODE" | Out-File $sum -Append -Encoding utf8

$cases = @(Get-ChildItem (Join-Path $PSScriptRoot "_dazip_cases") -Filter *.dazip | Sort-Object Name)
# The player's real DAZIPs, imported directly (Mer_Storage is already installed: should be a no-op).
$cases += Get-ChildItem (Join-Path $starter "payload") -Filter *.dazip | Sort-Object Name
foreach ($c in $cases) {
    $n = [IO.Path]::GetFileNameWithoutExtension($c.Name) -replace '[^A-Za-z0-9_-]', '_'
    $p = Join-Path $t "$n.json"
    & $cli plan --source $c.FullName --game $g --user $u --data-root $data --archive-tool $seven --out $p --json *> (Join-Path $log "$n-plan.json")
    $pe = $LASTEXITCODE
    $line = "$($c.Name): plan=$pe"
    if ($pe -eq 0 -and (Test-Path $p)) {
        & $cli apply --plan $p --game $g --user $u --data-root $data --json *> (Join-Path $log "$n-apply.json")
        $ae = $LASTEXITCODE
        $line += " apply=$ae"
        if ($ae -eq 0) {
            $before = (Get-Content (Join-Path $u "Settings\AddIns.xml") -Raw)
            $hist = & $cli history --data-root $data --json | Out-String | ConvertFrom-Json
            $tx = @($hist)[0]; $txId = if ($tx.transactionId) { $tx.transactionId } else { $tx.TransactionId }
            & $cli undo --transaction $txId --game $g --user $u --data-root $data --json *> (Join-Path $log "$n-undo.json")
            $line += " undo=$LASTEXITCODE"
            $after = (Get-Content (Join-Path $u "Settings\AddIns.xml") -Raw)
            $line += " addins-changed-then-restored=" + ($before -ne $after)
        }
    }
    $line | Out-File $sum -Append -Encoding utf8
}
"== done ==" | Out-File $sum -Append -Encoding utf8
