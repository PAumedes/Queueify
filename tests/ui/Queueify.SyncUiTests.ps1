# UI test for connecting Sync, against the local Firestore emulator.
#
#   1. Start the emulator with tools\firestore.rules on 127.0.0.1:8080 (see README, "Running the tests").
#   2. powershell -ExecutionPolicy Bypass -File tests\ui\Queueify.SyncUiTests.ps1 -Exe <path to Queueify.exe>
#
# Runs the app in portable mode (a Data folder next to the exe); any Data files already there are backed
# up and restored, and a Data folder the test created is removed, like in Queueify.UiTests.ps1.
param([Parameter(Mandatory)] [string]$Exe, [string]$Emulator = '127.0.0.1:8080')
$Exe = (Resolve-Path $Exe).Path

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [System.Windows.Automation.AutomationElement]
$Tree = [System.Windows.Automation.TreeScope]
$Cond = [System.Windows.Automation.Condition]
$script:failures = 0
. (Join-Path $PSScriptRoot 'Evidence.ps1')

function Check([bool]$ok, [string]$what) {
    if (-not $ok) { $script:failures++ }
    '{0}  {1}' -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $what
}
function All { $script:root.FindAll($Tree::Descendants, $Cond::TrueCondition) }
function Find([string]$name, [string]$type = '*') {
    All | Where-Object { $_.Current.Name -like $name -and $_.Current.ControlType.ProgrammaticName -like "ControlType.$type" } | Select-Object -First 1
}
function FindId([string]$id) { All | Where-Object { $_.Current.AutomationId -eq $id } | Select-Object -First 1 }
# For what a click, a key or a new page should make appear: the tree can be without it for a moment. A
# single Find is for what is already there, or may or must be absent.
function Wait-Find([string]$name, [string]$type = '*', [int]$seconds = 15) {
    for ($i = 0; $i -lt $seconds * 2; $i++) { $el = Find $name $type; if ($el) { return $el }; Start-Sleep -Milliseconds 500 }
    $null
}
function Invoke($el) {
    $pattern = $null
    if ($el.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) { $pattern.Invoke() }
    else { $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select() }
    Start-Sleep -Milliseconds 1200
}
function SetText($el, [string]$text) { $el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($text) }

$data = Join-Path (Split-Path $Exe) 'Data'
# A Data folder left behind would switch that copy to portable mode, away from its real queue.
$hadData = Test-Path $data
$files = 'queueify.db', 'settings.json', 'ui.json', 'crash.log'
$backup = Join-Path ([System.IO.Path]::GetTempPath()) ("queueify-uitest-backup-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $backup | Out-Null
# As in Queueify.UiTests.ps1: a scratch LOCALAPPDATA for the copy the starter unpacks, and the app's own
# process followed (the exe under test, or that unpacked copy). Only these are stopped.
$realLocalAppData = $env:LOCALAPPDATA
$env:LOCALAPPDATA = Join-Path ([System.IO.Path]::GetTempPath()) ("queueify-uitest-local-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $env:LOCALAPPDATA | Out-Null
$appCache = Join-Path $env:LOCALAPPDATA 'Queueify\app'
# The download (a starter) shows its own loading screen while it unpacks; only the app it starts counts.
$isStarter = [System.Text.Encoding]::ASCII.GetString([System.IO.File]::ReadAllBytes($Exe), (Get-Item $Exe).Length - 8, 8) -like 'QFYAPP*'
function Get-AppProcess {
    Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and (($_.Path -eq $Exe -and -not $isStarter) -or $_.Path.StartsWith("$appCache\", [StringComparison]::OrdinalIgnoreCase)) }
}
function Stop-TestApp {
    Get-AppProcess | ForEach-Object { $_.Kill(); $_.WaitForExit(10000) | Out-Null }
}
Stop-TestApp

# Whatever happens below (a failed step, no emulator, Ctrl+C), the app is closed and the real data put back.
# The backup itself happens inside, so even a half-done backup is restored.
try {

foreach ($f in $files) { $p = Join-Path $data $f; if (Test-Path $p) { Move-Item $p (Join-Path $backup $f) -ErrorAction Stop } }

# Skip the first-run tour so it doesn't cover the dialog.
New-Item -ItemType Directory -Force $data | Out-Null
'{ "TourSeen": true, "Language": "en" }' | Set-Content -Encoding UTF8 (Join-Path $data 'ui.json')

$env:QUEUEIFY_FIRESTORE_EMULATOR = $Emulator
Start-Process $Exe | Out-Null
$proc = $null
for ($i = 0; $i -lt 60 -and -not $proc; $i++) { Start-Sleep -Milliseconds 500; $proc = Get-AppProcess | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1 }
Start-Sleep 3
$script:root = $A::FromHandle($proc.MainWindowHandle)

$sync = Find 'Sync*' 'ListItem'
Check ($sync.Current.Name -like 'Sync: keep*') "sync item before connecting: $($sync.Current.Name)"
# Triggered twice in a row (like a quick double-click): must open one dialog, not crash.
$sync.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
$sync.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep 2
Check ($null -ne (Wait-Find 'Copy security rules' 'Button')) 'setup dialog lists the Firebase steps (opened by a double trigger)'
Check (-not (Test-Path (Join-Path $data 'crash.log'))) 'a double trigger does not crash'
Check ((FindId 'PageTitle').Current.Name -eq 'To listen') 'the current page stays "To listen"'

Invoke (Find 'Connect' 'Button')
Check ($null -ne (Wait-Find 'Paste the Firebase project ID*')) 'an empty project id is rejected inside the dialog'

SetText (Find 'Firebase project ID' 'Edit') 'https://console.firebase.google.com/u/0/project/demo-queueify/firestore'
Invoke (Find 'Connect' 'Button')
Start-Sleep 3
$code = Wait-Find 'Sync code' 'Edit'
$codeText = if ($code) { $code.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } else { '' }
Check ($codeText -like 'queueify:demo-queueify:*') "connected; sync code shown: $codeText"
Invoke (FindId 'CloseButton')
Check ($null -ne (Wait-Find 'Synced*' 'ListItem')) "sync item after connecting: $((Find '*ynced*' 'ListItem').Current.Name)"

SetText (Find 'Find an album' 'Edit') 'Virus - Locura 1985'
Start-Sleep 2
Invoke (Wait-Find 'Add *without a link' 'Hyperlink')
Start-Sleep 4

$proc.CloseMainWindow() | Out-Null
if (-not $proc.WaitForExit(10000)) { $proc.Kill() }
$settings = Get-Content (Join-Path $data 'settings.json') -Raw | ConvertFrom-Json
Check ($settings.CloudProjectId -eq 'demo-queueify' -and $settings.CloudQueueKey.Length -ge 32) 'connection saved'

$key = $settings.CloudQueueKey
$query = '{"structuredQuery":{"from":[{"collectionId":"albums"}]}}'
$res = Invoke-RestMethod -Method Post -ContentType 'application/json' -Body $query "http://$Emulator/v1/projects/demo-queueify/databases/(default)/documents/queues/${key}:runQuery"
$albums = @($res | Where-Object { $_.document } | ForEach-Object { "$($_.document.fields.artist.stringValue) / $($_.document.fields.album.stringValue) / $($_.document.fields.year.integerValue)" })
Check ($albums -contains 'Virus / Locura / 1985') "album reached Firestore: $($albums -join '; ')"
Check (-not (Test-Path (Join-Path $data 'crash.log'))) 'no crash log'

}
catch {
    Check $false "test stopped with an error: $_"
    Save-Evidence 'sync' $_
}
finally {
    Stop-TestApp
    # The backup folder is only deleted when every original made it back.
    $allBack = $true
    foreach ($f in $files) {
        $p = Join-Path $data $f
        $saved = Join-Path $backup $f
        try {
            if (Test-Path $saved) { Move-Item $saved $p -Force -ErrorAction Stop }
            elseif (Test-Path $p) { Remove-Item $p -ErrorAction Stop }
        }
        catch {
            $allBack = $false
            "WARNING: couldn't restore $f ($_). The original is still in $backup"
        }
    }
    if ($allBack) { Remove-Item $backup -Recurse -ErrorAction SilentlyContinue }
    if (-not $hadData -and (Test-Path $data) -and -not (Get-ChildItem $data -Force)) { Remove-Item $data }
    Start-Sleep 1
    Remove-Item $env:LOCALAPPDATA -Recurse -Force -ErrorAction SilentlyContinue
    $env:LOCALAPPDATA = $realLocalAppData
}
"`n$script:failures failure(s)"
exit $script:failures
