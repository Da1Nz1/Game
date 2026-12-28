param([switch]$TestOnly)
[Console]::OutputEncoding = [Text.Encoding]::UTF8
# Builds the manager, publishes it into the starter folder, then installs every pack
# component into a throw-away copy of the synthetic GAME/USER fixtures and undoes it.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$starter = Join-Path $PSScriptRoot "DAO_Starter_0.2.0"
$log = Join-Path $PSScriptRoot "logs"
New-Item -ItemType Directory -Force -Path $log | Out-Null
$dotnet = Join-Path $env:USERPROFILE ".dotnet9\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

if (-not $TestOnly) {
"== tests ==" | Out-File (Join-Path $log "status.txt") -Encoding utf8
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "scripts\test.ps1") -Configuration Release *> (Join-Path $log "tests.log")
"tests-exit=$LASTEXITCODE" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8

"== publish ==" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
$manager = Join-Path $starter "manager"
if (Test-Path $manager) { Remove-Item $manager -Recurse -Force }
& $dotnet publish (Join-Path $root "src\DaoModManager.App\DaoModManager.App.csproj") -c Release -r win-x64 --self-contained true `
    -p:DebugType=None -p:DebugSymbols=false -p:PublishSingleFile=false -o $manager --nologo *> (Join-Path $log "publish.log")
"publish-exit=$LASTEXITCODE" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8

}
"== isolated install test ==" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
$cli = Join-Path $root "src\DaoModManager.Cli\bin\Release\net9.0-windows\dao-mm-cli.exe"
$t = Join-Path $PSScriptRoot "_test"
if (Test-Path $t) { Remove-Item $t -Recurse -Force }
New-Item -ItemType Directory -Force -Path $t | Out-Null
Copy-Item (Join-Path $root "tests\fixtures\samples\base\GAME") (Join-Path $t "GAME") -Recurse
Copy-Item (Join-Path $root "tests\fixtures\samples\base\USER") (Join-Path $t "USER") -Recurse
# A brand-new player has no other mods; drop the fixture's sample override folders.
Get-ChildItem (Join-Path $t "USER\packages\core\override") -Directory -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
# 可选：starter\_local\designerscripts.erf 是本机游戏的《觉醒》脚本包（不进仓库），有它才能测 4 个《觉醒》脚本。
$ep1Real = Join-Path $PSScriptRoot "_local\designerscripts.erf"
$ep1 = Join-Path $t "GAME\packages\core_ep1\data\designerscripts.erf"
if (Test-Path $ep1Real) { New-Item -ItemType Directory -Force -Path (Split-Path $ep1) | Out-Null; Copy-Item $ep1Real $ep1 -Force }
$packAll = Join-Path $t "packall"
New-Item -ItemType Directory -Force -Path $packAll | Out-Null
$pack = Get-Content (Join-Path $starter "pack.json") -Raw -Encoding utf8 | ConvertFrom-Json
foreach ($c in $pack.components) {
    $c.defaultSelected = -not ($c.componentId -in @("anim-m","dafix","tactics-sp","tactics-ep1","3dm-bilingual","tianmiao-bilingual","tianmiao-font","3dm-modtext"))
    if ($c.componentId -eq "dafix") { $c.optional = $true }
}
$pack | ConvertTo-Json -Depth 20 | Set-Content (Join-Path $packAll "pack.json") -Encoding utf8
$data = Join-Path $t "data"
$seven = Join-Path $root "third_party\7zip\7z.exe"
$g = Join-Path $t "GAME"; $u = Join-Path $t "USER"
& $cli share-plan --pack $packAll --game $g --user $u --data-root $data --archive-tool $seven --search (Join-Path $starter "payload") --out (Join-Path $t "plan.json") --json *> (Join-Path $log "share-plan.json")
"share-plan-exit=$LASTEXITCODE" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
if (Test-Path (Join-Path $t "plan.json")) {
    & $cli apply --plan (Join-Path $t "plan.json") --game $g --user $u --data-root $data --archive-tool $seven --json *> (Join-Path $log "apply.json")
    "apply-exit=$LASTEXITCODE" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
    & $cli scan --game $g --user $u --data-root $data *> (Join-Path $log "scan-after.txt")
    $files = (Get-ChildItem (Join-Path $u "packages") -Recurse -File | Measure-Object).Count
    "user-files-after-apply=$files" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
    # 1.3: every No-Friendly-Fire script must be on disk, each exactly once.
    $ffDir = Join-Path $u "packages\core\override\z-no-friendly-fire"
    $ff = @(Get-ChildItem $ffDir -Filter *.ncs -ErrorAction SilentlyContinue)
    $dup = @($ff | Where-Object { @(Get-ChildItem (Join-Path $u "packages\core\override") -Recurse -Filter $_.Name).Count -ne 1 })
    $ep1n = @(Get-ChildItem (Join-Path $u "packages\core_ep1\override\z-no-friendly-fire") -Filter *.ncs -ErrorAction SilentlyContinue).Count
    "no-ff-files=$($ff.Count) duplicates=$($dup.Count) awakening=$ep1n" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
    & $cli history --data-root $data --json *> (Join-Path $log "history.json")
    $txId = (Get-Content (Join-Path $log "apply.json") -Raw -Encoding utf8 | ConvertFrom-Json).transactionId
    if (!$txId) {throw "The full-pack test did not create a transaction."}
    & $cli undo --transaction $txId --game $g --user $u --data-root $data --archive-tool $seven --json *> (Join-Path $log "undo.json")
    "undo-exit=$LASTEXITCODE" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
    $after = (Get-ChildItem (Join-Path $u "packages") -Recurse -File | Measure-Object).Count
    "user-files-after-undo=$after" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
}
# 3DM language path (plan only; protected-language checks run on a fresh USER)
& $cli share-plan --pack $packAll --game $g --user $u --data-root $data --archive-tool $seven --search (Join-Path $starter "payload") --language 3dm-bilingual --out (Join-Path $t "plan-3dm.json") --json *> (Join-Path $log "share-plan-3dm.json")
"share-plan-3dm-exit=$LASTEXITCODE" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
# DAFix separately (needs its own confirmation flag)
& $cli plan --source (Join-Path $starter "payload\DAFix_v0.0.3.zip") --game $g --user $u --data-root $data --archive-tool $seven --dafix --out (Join-Path $t "dafix-plan.json") --json *> (Join-Path $log "dafix-plan.json")
"dafix-plan-exit=$LASTEXITCODE" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
$dj = Get-Content (Join-Path $log "dafix-plan.json") -Raw
"dafix-plan-targets-bin_ship=" + [bool]($dj -match 'bin_ship/DAFix\.asi' -and $dj -notmatch 'override/DAFix') | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
"== done ==" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
# Real pack defaults (DAFix is required): DAFix must target GAME bin_ship, not an override folder.
& $cli share-plan --pack $starter --game $g --user $u --data-root $data --archive-tool $seven --search (Join-Path $starter "payload") --out (Join-Path $t "plan-default.json") --json *> (Join-Path $log "share-plan-default.json")
"share-plan-default-exit=$LASTEXITCODE" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
$pd = if (Test-Path (Join-Path $t "plan-default.json")) { Get-Content (Join-Path $t "plan-default.json") -Raw } else { "" }
"default-plan-dafix-bin_ship=" + [bool](($pd -match 'bin_ship/DAFix\.asi') -and ($pd -notmatch 'override/DAFix')) | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
# Tianmiao 1.05 language options with the real ZIPs (plan only)
foreach ($tm in @("tianmiao-bilingual", "tianmiao-font")) {
    $tp = Join-Path $t "plan-$tm.json"
    & $cli share-plan --pack $starter --game $g --user $u --data-root $data --archive-tool $seven --search (Join-Path $starter "payload") --language $tm --out $tp --json *> (Join-Path $log "share-plan-$tm.json")
    "share-plan-$tm-exit=$LASTEXITCODE" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
    $tj = if (Test-Path $tp) { Get-Content $tp -Raw } else { "" }
    $folder = if ($tm -eq "tianmiao-bilingual") { "Tianmiao105_Bilingual" } else { "Tianmiao105_Font" }
    "$tm-targets-folder=" + [bool]($tj -match "override/$folder/core_en-us\.tlk") | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
    "$tm-no-3dm=" + [bool]($tj -notmatch 'override/3DM/') | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
}
# 1.3: install everything, then switch language for real; mod text must follow and leave nothing behind.
$ov = Join-Path $u "packages\core\override"
foreach ($step in @("tianmiao-bilingual", "tianmiao-font", "3dm-bilingual", "tianmiao-bilingual", "english")) {
    $sp = Join-Path $t "plan-switch.json"
    if (Test-Path $sp) { Remove-Item $sp -Force }
    & $cli share-plan --pack $packAll --game $g --user $u --data-root $data --archive-tool $seven --search (Join-Path $starter "payload") --language $step --out $sp --json *> (Join-Path $log "switch-plan-$step.json")
    $pe = $LASTEXITCODE
    & $cli apply --plan $sp --game $g --user $u --data-root $data --archive-tool $seven --json *> (Join-Path $log "switch-apply-$step.json")
    $ae = $LASTEXITCODE
    $n = @("Tianmiao105_Bilingual\ModText", "Tianmiao105_Font\ModText", "ModText_3DM") | ForEach-Object { @(Get-ChildItem (Join-Path $ov $_) -File -ErrorAction SilentlyContinue).Count }
    $own = @(Get-ChildItem (Join-Path $u "AddIns") -Recurse -Filter "ES_Learned_Forms*_en-us.tlk" -ErrorAction SilentlyContinue).Count
    "switch-$step plan=$pe apply=$ae modtext(bi/zh/3dm)=$($n -join '/') forms-own-tlk=$own" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
}
# 《觉醒》版本不符、或已有同名脚本时，只能跳过《觉醒》部分，不能挡住整个安装。
if (Test-Path $ep1Real) {
    foreach ($case in @("ok", "version", "shadow")) {
        $t3 = Join-Path $t "ep1-$case"
        New-Item -ItemType Directory -Force -Path $t3 | Out-Null
        Copy-Item (Join-Path $root "tests\fixtures\samples\base\GAME") (Join-Path $t3 "GAME") -Recurse
        Copy-Item (Join-Path $root "tests\fixtures\samples\base\USER") (Join-Path $t3 "USER") -Recurse
        Get-ChildItem (Join-Path $t3 "USER\packages\core\override") -Directory -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
        $e = Join-Path $t3 "GAME\packages\core_ep1\data\designerscripts.erf"
        New-Item -ItemType Directory -Force -Path (Split-Path $e) | Out-Null
        if ($case -eq "version") { [IO.File]::WriteAllBytes($e, (New-Object byte[] 4096)) } else { Copy-Item $ep1Real $e -Force }
        if ($case -eq "shadow") {
            $o = Join-Path $t3 "USER\packages\core_ep1\override\Other"; New-Item -ItemType Directory -Force -Path $o | Out-Null
            Set-Content (Join-Path $o "gxa_cone.ncs") "other mod"
        }
        $pp = Join-Path $t3 "plan.json"; $gg = Join-Path $t3 "GAME"; $uu = Join-Path $t3 "USER"; $dd = Join-Path $t3 "data"
        & $cli share-plan --pack $packAll --game $gg --user $uu --data-root $dd --archive-tool $seven --search (Join-Path $starter "payload") --out $pp --json *> (Join-Path $log "ep1-$case-plan.json")
        $pe = $LASTEXITCODE
        & $cli apply --plan $pp --game $gg --user $uu --data-root $dd --archive-tool $seven --json *> (Join-Path $log "ep1-$case-apply.json")
        $ae = $LASTEXITCODE
        $n0 = @(Get-ChildItem (Join-Path $uu "packages\core\override\z-no-friendly-fire") -Filter *.ncs -ErrorAction SilentlyContinue).Count
        $n1 = @(Get-ChildItem (Join-Path $uu "packages\core_ep1\override\z-no-friendly-fire") -Filter *.ncs -ErrorAction SilentlyContinue).Count
        "ep1-$case plan=$pe apply=$ae base=$n0 awakening=$n1" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
    }
}
"== done2 ==" | Out-File (Join-Path $log "status.txt") -Append -Encoding utf8
