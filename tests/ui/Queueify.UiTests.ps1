# UI tests for Queueify, driven through Windows UI Automation.
#
#   powershell -ExecutionPolicy Bypass -File tests\ui\Queueify.UiTests.ps1 -Exe <path to Queueify.exe>
#
# Starts the app in portable mode with an empty Data folder next to the exe, so it behaves like a first run
# (no API keys, no sync). Data files already there are put back afterwards, and a Data folder the tests
# created is removed. The default mode (data in %LOCALAPPDATA%\Queueify) is checked by tools\package.ps1.
# Prints PASS/FAIL per check and exits with the number of failures.
param([Parameter(Mandatory)] [string]$Exe)
$Exe = (Resolve-Path $Exe).Path

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
$A = [System.Windows.Automation.AutomationElement]
$Tree = [System.Windows.Automation.TreeScope]
$Cond = [System.Windows.Automation.Condition]
$script:failures = 0
. (Join-Path $PSScriptRoot 'Evidence.ps1')

function Check([bool]$ok, [string]$what) {
    if (-not $ok) { $script:failures++ }
    '{0}  {1}' -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $what
}

# The download is a starter that unpacks the app into %LOCALAPPDATA%\Queueify\app and runs it from there.
# The tests point LOCALAPPDATA at a scratch folder, so that copy never lands in the real one, and follow
# the app's own process: the exe under test itself, or the copy it unpacked.
$realLocalAppData = $env:LOCALAPPDATA
$env:LOCALAPPDATA = Join-Path ([System.IO.Path]::GetTempPath()) ("queueify-uitest-local-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $env:LOCALAPPDATA | Out-Null
$appCache = Join-Path $env:LOCALAPPDATA 'Queueify\app'
# The download (a starter) shows its own loading screen while it unpacks; only the app it starts counts.
$isStarter = [System.Text.Encoding]::ASCII.GetString([System.IO.File]::ReadAllBytes($Exe), (Get-Item $Exe).Length - 8, 8) -like 'QFYAPP*'
function Get-AppProcess {
    Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and (($_.Path -eq $Exe -and -not $isStarter) -or $_.Path.StartsWith("$appCache\", [StringComparison]::OrdinalIgnoreCase)) }
}

function Start-App {
    $before = @(Get-AppProcess | ForEach-Object Id)
    Start-Process $Exe | Out-Null
    $p = $null
    for ($i = 0; $i -lt 60 -and -not $p; $i++) {
        Start-Sleep -Milliseconds 500
        $p = Get-AppProcess | Where-Object { $_.Id -notin $before -and $_.MainWindowHandle -ne 0 } | Select-Object -First 1
    }
    Start-Sleep 3
    $script:proc = $p
    $script:root = $A::FromHandle($p.MainWindowHandle)
}

function Stop-App {
    $script:proc.CloseMainWindow() | Out-Null
    if (-not $script:proc.WaitForExit(10000)) { $script:proc.Kill(); $script:proc.WaitForExit(10000) | Out-Null }
}

# Only the copy under test is stopped; a Queueify running from another folder is left alone.
function Stop-TestApp {
    Get-AppProcess | ForEach-Object { $_.Kill(); $_.WaitForExit(10000) | Out-Null }
}

# FindAll can throw "Unrecognized error" while the window is changing (a card opening); it works a moment later.
function All {
    for ($try = 1; ; $try++) {
        try { return $script:root.FindAll($Tree::Descendants, $Cond::TrueCondition) }
        catch { if ($try -ge 5) { throw }; Start-Sleep -Milliseconds 300 }
    }
}
function Find([string]$name, [string]$type = '*') {
    All | Where-Object { $_.Current.Name -like $name -and $_.Current.ControlType.ProgrammaticName -like "ControlType.$type" } | Select-Object -First 1
}
# Only for what a check expects to be there: right after a change (typing, focus scrolling the page) it can
# be missing from the tree for a moment, so ask again for up to 3 s.
function FindId([string]$id) {
    for ($try = 1; ; $try++) {
        $found = All | Where-Object { $_.Current.AutomationId -eq $id } | Select-Object -First 1
        if ($found -or $try -ge 10) { return $found }
        Start-Sleep -Milliseconds 300
    }
}
# For what a click, a key or a new page should make appear: the tree can be without it for a moment. A
# single Find is for what is already there, or may or must be absent.
function Wait-Find([string]$name, [string]$type = '*', [int]$seconds = 15) {
    for ($i = 0; $i -lt $seconds * 2; $i++) { $el = Find $name $type; if ($el) { return $el }; Start-Sleep -Milliseconds 500 }
    $null
}
function Invoke($el) { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 800 }
function Select-Item($el) { $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 800 }
function SetText($el, [string]$text) { $el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($text) }
function Keys([string]$keys) {
    # The window itself can't take UI Automation focus (its children can); keys go to the foreground window anyway.
    try { $script:root.SetFocus() } catch { }
    [System.Windows.Forms.SendKeys]::SendWait($keys)
    Start-Sleep -Milliseconds 800
}

# Fresh start: the Data files next to the exe are moved to a backup folder first and put back at
# the end, so running the tests against a real copy never loses a queue, keys or sync settings.
# A Data folder left behind would switch that copy to portable mode, away from its real queue.
$data = Join-Path (Split-Path $Exe) 'Data'
$hadData = Test-Path $data
$files = 'queueify.db', 'settings.json', 'ui.json', 'crash.log'
$backup = Join-Path ([System.IO.Path]::GetTempPath()) ("queueify-uitest-backup-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $backup | Out-Null
Stop-TestApp

# Puts every original file back. The backup folder is only deleted when all of them made it;
# otherwise it stays and its path is printed, so the user's data is never lost.
function Restore-Data {
    $allBack = $true
    foreach ($f in $files) {
        $path = Join-Path $data $f
        $saved = Join-Path $backup $f
        try {
            if (Test-Path $saved) { Move-Item $saved $path -Force -ErrorAction Stop }
            elseif (Test-Path $path) { Remove-Item $path -ErrorAction Stop }
        }
        catch {
            $allBack = $false
            "WARNING: couldn't restore $f ($_). The original is still in $backup"
        }
    }
    if ($allBack) { Remove-Item $backup -Recurse -ErrorAction SilentlyContinue }
    if (-not $hadData -and (Test-Path $data) -and -not (Get-ChildItem $data -Force)) { Remove-Item $data }
}

# Whatever happens below (a failed step, Ctrl+C), the app is closed and the real data put back.
# The backup itself happens inside, so even a half-done backup is restored.
try {

foreach ($f in $files) {
    $path = Join-Path $data $f
    if (Test-Path $path) { Move-Item $path (Join-Path $backup $f) -ErrorAction Stop }
}

# The checks read English texts, whatever language Windows is in. Everything else is a first run.
function Set-FirstRun { New-Item -ItemType Directory -Force $data | Out-Null; '{ "Language": "en" }' | Set-Content -Encoding UTF8 (Join-Path $data 'ui.json') }
Set-FirstRun

# ── Closing the app during the tour must not bring the tour back ──
Start-App
Check ($null -ne (Wait-Find '*1 of 4*')) 'quick tour starts on a first run'
Stop-App
# The single-file app runs from a copy unpacked elsewhere; in portable mode its data must still land next to the exe.
Check ((Get-Content -Raw (Join-Path $data 'ui.json')) -match '"TourSeen":\s*true') 'layout is saved in the Data folder next to Queueify.exe'
Start-App
Check ($null -eq (Find '*of 4*')) 'quick tour does not come back after closing the app mid-tour'
Stop-App
Set-FirstRun

Start-App

# ── First run: quick tour ──
Check ($null -ne (Wait-Find '*1 of 4*')) 'quick tour starts on first run (step 1 of 4)'
foreach ($step in 2..4) {
    Invoke (Wait-Find 'Next' 'Button')
    Check ($null -ne (Wait-Find "*$step of 4*")) "quick tour step $step of 4"
}
Invoke (Wait-Find 'Done' 'Button')
Check ($null -eq (Find '*of 4*')) 'quick tour closes with Done'

# ── Navigation and page headers ──
foreach ($item in 'To listen', 'Listened', 'Magazine photo', 'Help', 'Settings') {
    Check ($null -ne (Find "$item*" 'ListItem')) "navigation item: $item"
}
$sync = Find 'Sync*' 'ListItem'
Check ($null -ne $sync) "navigation item: Sync ($($sync.Current.Name))"
Check ($null -ne (FindId 'PageTitle') -and (FindId 'PageTitle').Current.Name -eq 'To listen') 'page title shows "To listen"'
Check ((FindId 'PageSummary').Current.Name -like 'Nothing waiting*') "page summary: $((FindId 'PageSummary').Current.Name)"

# ── Add albums panel: both fields titled alike, the magazine field explains itself ──
$magazineTitle = Find 'Magazine (optional)' 'Text'
$searchTitle = Find 'Find an album' 'Text'
Check ($null -ne $magazineTitle -and $null -ne $searchTitle -and
       $magazineTitle.Current.BoundingRectangle.Height -eq $searchTitle.Current.BoundingRectangle.Height) `
    "field titles have the same size ($($magazineTitle.Current.BoundingRectangle.Height) vs $($searchTitle.Current.BoundingRectangle.Height))"
Check ($null -ne (Find 'Saved with every album*' 'Text')) 'the magazine field says what it is for'
Check ($null -ne $magazineTitle -and $null -ne $searchTitle -and
       $searchTitle.Current.BoundingRectangle.Top -lt $magazineTitle.Current.BoundingRectangle.Top) `
    'the search comes first; the optional magazine field is below it'
# With nothing to report, the line for search results takes no room: the fields sit close together.
$searchEdit = Find 'Find an album' 'Edit'
$gap = if ($searchEdit -and $magazineTitle) { $magazineTitle.Current.BoundingRectangle.Top - $searchEdit.Current.BoundingRectangle.Bottom } else { 999 }
# (What's left is the field title's own spacing: 25 px here at 150 %; an empty status line made it 45.)
Check ($gap -lt 30) "no empty gap between the search and the magazine field ($gap px)"
# ── Every button says what it does ──
$unnamed = All | Where-Object {
    $_.Current.ControlType.ProgrammaticName -in 'ControlType.Button', 'ControlType.SplitButton' -and
    -not $_.Current.IsOffscreen -and [string]::IsNullOrWhiteSpace($_.Current.Name)
}
Check (@($unnamed).Count -eq 0) "all visible buttons have names ($(@($unnamed).Count) unnamed: $((@($unnamed) | ForEach-Object { $_.Current.AutomationId }) -join ', '))"

# ── Add an album (no API keys yet: add without a link) ──
SetText (Find 'Find an album' 'Edit') 'Charly Garcia - Clics Modernos 1983'
Start-Sleep 2
$addLink = Wait-Find 'Add *without a link' 'Hyperlink'
Check ($null -ne $addLink) 'offers to add without a link when no service is connected'
$magazineBox = Find 'Magazine (optional)' 'Edit'
# Measured again for up to 3 s: right after the search the panel may still be laying out.
$below = $false
for ($i = 0; $i -lt 10 -and -not $below -and $addLink -and $magazineBox; $i++) {
    $below = $addLink.Current.BoundingRectangle.Bottom -le $magazineBox.Current.BoundingRectangle.Top
    if (-not $below) { Start-Sleep -Milliseconds 300 }
}
Check $below `
    "what the search found shows right under it, above the magazine field (link bottom $($addLink.Current.BoundingRectangle.Bottom), magazine top $($magazineBox.Current.BoundingRectangle.Top))"
Invoke $addLink
Check ((Find 'To listen*' 'ListItem').Current.Name -like '*1*') "badge counts 1 album: $((Find 'To listen*' 'ListItem').Current.Name)"
Check ($null -ne (Wait-Find 'Clics Modernos' 'Text')) 'album shows in the queue'
Check ((FindId 'PageSummary').Current.Name -like '1 album waiting*') "summary updates: $((FindId 'PageSummary').Current.Name)"
Check ($null -ne (Wait-Find 'Added *Clics Modernos*')) 'notification with Undo after adding'

# ── Listened + undo ──
Invoke (Wait-Find 'Mark as listened' 'Button')
Check ((Find 'Listened*' 'ListItem').Current.Name -like '*1*') "listened badge: $((Find 'Listened*' 'ListItem').Current.Name)"
Invoke (Wait-Find 'Undo' 'Button')
Check ((Find 'To listen*' 'ListItem').Current.Name -like '*1*' -and (Find 'Listened*' 'ListItem').Current.Name -eq 'Listened') `
    "undo moves it back: $((Find 'To listen*' 'ListItem').Current.Name) / $((Find 'Listened*' 'ListItem').Current.Name)"

# ── Views and panel ──
$covers = Find 'Cover view*'
$covers.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
Start-Sleep 1
Check ($null -ne (Wait-Find 'Clics Modernos' 'Text')) 'cover view shows the album'
Invoke (Find 'Hide this panel*' 'Button')
$rail = Wait-Find 'Show the Add albums panel*' 'Button'
Check ($null -eq (Find 'Find an album' 'Edit') -and $null -eq (Find 'Magazine*' 'Edit') -and $null -ne $rail) `
    'add panel hides and a rail offers it back'
# The way back sits where the panel was (left of the page), not somewhere else on the screen.
Check ($null -ne $rail -and $rail.Current.BoundingRectangle.Right -lt (FindId 'PageTitle').Current.BoundingRectangle.Left) `
    'the rail is on the left, where the panel was'

# ── Photo page ──
Select-Item (Find 'Magazine photo*' 'ListItem')
Check ((FindId 'PageTitle').Current.Name -eq 'Magazine photo') 'photo page title'
Check ($null -ne (Wait-Find 'Open photo*' 'Button')) 'photo page offers Open photo'

# Reading a photo goes through Windows' clipboard, imaging and OCR, all calls compiled ahead of time in the
# download. The page's lines are buttons, so they work by keyboard and screen reader too.
# (Replaces the clipboard's content with the test photo.)
Add-Type -AssemblyName System.Drawing
$photo = [System.Drawing.Image]::FromFile((Resolve-Path "$PSScriptRoot\..\..\Queueify.Tests\TestData\magazine-page.png").Path)
[System.Windows.Forms.Clipboard]::SetImage($photo); $photo.Dispose()
# Reading a photo opens the Add albums panel; put it back as it was for the checks after this one.
$paneWasHidden = $null -ne (Find 'Show the Add albums panel*' 'Button')
Invoke (Wait-Find 'Paste*' 'Button')
$line = $null
for ($i = 0; $i -lt 20 -and -not $line; $i++) { Start-Sleep -Milliseconds 500; $line = Find 'Clics modernos (Interdisc, 1983)' 'Button' }
Check ($null -ne $line) 'a pasted magazine photo is read: its lines are buttons'
if ($line) {
    Invoke $line
    Check ((Wait-Find 'Find an album' 'Edit').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -eq 'Clics modernos 1983') `
        'choosing a line puts it in the search, tidied'
    SetText (Find 'Find an album' 'Edit') ''
}
if ($paneWasHidden -and $null -eq (Find 'Show the Add albums panel*' 'Button')) { Keys '^b' }

# ── Help (F1) ──
Keys '{F1}'
Check ((FindId 'PageTitle').Current.Name -eq 'Help') 'F1 opens Help'
Check ($null -eq (Find 'Show the Add albums panel*' 'Button')) 'Help uses the full width: no rail'
foreach ($section in 'Quick guide', 'Keyboard shortcuts', 'Troubleshooting', 'About Queueify') {
    Check ($null -ne (Wait-Find $section 'Text')) "help section: $section"
}
Check ($null -ne (Wait-Find 'Version 1.*' 'Text')) "about shows the version: $((Find 'Version*' 'Text').Current.Name)"
Check ($null -ne (Wait-Find 'Replay the quick tour' 'Button')) 'help can replay the tour'

Stop-App

# ── Second start: no tour, layout remembered ──
Start-App
Check ($null -eq (Find '*1 of 4*')) 'quick tour does not repeat on the next start'
Check ($null -ne (Wait-Find 'Clics Modernos' 'Text')) 'queue persisted'
$coverState = (Wait-Find 'Cover view*').GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
Check ($coverState -eq 'On') "cover view remembered ($coverState)"
Check ($null -eq (Find 'Find an album' 'Edit') -and $null -ne (Wait-Find 'Show the Add albums panel*' 'Button')) `
    'a hidden panel stays hidden after a restart, with the rail to bring it back'
Invoke (Find 'Show the Add albums panel*' 'Button')
Check ($null -ne (Wait-Find 'Find an album' 'Edit') -and $null -eq (Find 'Show the Add albums panel*' 'Button')) 'the rail brings the panel back'
Keys '^b'
$rail = Wait-Find 'Show the Add albums panel*' 'Button'
Check ($null -ne $rail -and $rail.Current.HasKeyboardFocus) 'Ctrl+B hides the panel and leaves keyboard focus on the rail'
Keys '^b'
Check ($null -ne (Wait-Find 'Find an album' 'Edit') -and (Find 'Find an album' 'Edit').Current.HasKeyboardFocus) 'Ctrl+B again brings it back, ready to type'

# ── Settings page ──
Select-Item (Find 'Settings*' 'ListItem')
Check ((FindId 'PageTitle').Current.Name -eq 'Settings') 'Settings opens as a page'
Check ($null -eq (Find 'Find an album' 'Edit') -and $null -eq (Find 'Show the Add albums panel*' 'Button')) 'Settings uses the full width'
foreach ($section in 'Music services', 'Appearance', 'Sync between your PCs') {
    Check ($null -ne (Wait-Find $section 'Text')) "settings section: $section"
}
foreach ($service in 'Tidal', 'Spotify') {
    $card = FindId "${service}Card"
    Check ($null -ne $card -and $null -ne (Wait-Find "$service logo" 'Image')) "$service has its own card with its logo"
}
Check ((FindId 'TidalStatus').Current.Name -like 'Not connected*') "Tidal status before keys: $((FindId 'TidalStatus').Current.Name)"
$tidalCard = FindId 'TidalCard'
$tidalCard.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
Start-Sleep 1
SetText (FindId 'TidalClientId') 'test-client-id'
(FindId 'TidalClientSecret').SetFocus()
[System.Windows.Forms.SendKeys]::SendWait('test-secret')
Invoke (FindId 'TidalSave')
for ($i = 0; $i -lt 30 -and (FindId 'TidalStatus').Current.Name -like 'Testing*'; $i++) { Start-Sleep 1 }
# Fake keys: Tidal refuses them (or, offline, can't be reached). Either way never "connected".
$status = (FindId 'TidalStatus').Current.Name
Check ($status -notlike 'Testing*' -and $status -notlike 'Searches include*' -and $status -notlike 'Not connected*') "fake keys are not shown as working: $status"
Check ($null -ne (FindId 'TidalRemove')) 'keys that failed the test can still be removed'
Invoke (FindId 'TidalRemove')
Check ((FindId 'TidalStatus').Current.Name -like 'Not connected*') "removed: $((FindId 'TidalStatus').Current.Name)"
Invoke (Wait-Find 'Undo' 'Button')
Check ((FindId 'TidalStatus').Current.Name -notlike 'Not connected*') "undo puts the keys back: $((FindId 'TidalStatus').Current.Name)"

$country = FindId 'CountryBox'
Check ($null -ne $country -and $country.Current.ControlType.ProgrammaticName -eq 'ControlType.ComboBox') 'country is a dropdown'
$countryValue = $country.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection() | ForEach-Object { $_.Current.Name }
Check ($countryValue -eq 'Argentina') "country shows its name: $countryValue"

# Text recognition: what's installed, which one reads photos, and installing more.
Check ($null -ne (Find 'Text recognition (magazine photos)' 'Text')) 'settings section: Text recognition'
$ocrBox = FindId 'OcrLanguageBox'
$ocrValue = "$(if ($ocrBox) { $ocrBox.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection() | ForEach-Object { $_.Current.Name } })"
Check ($ocrValue -like 'Automatic*') "photos are read in: $ocrValue"
$installed = "$((FindId 'OcrInstalledList').Current.Name)"
Check ($installed.Length -gt 0) "installed text recognition languages are listed: $installed"
Check ($null -ne (FindId 'OcrInstallBox') -and $null -ne (FindId 'OcrInstallButton')) 'more languages can be installed'
Check ($null -ne (Find 'Windows language settings' 'Hyperlink')) 'a way out to Windows language settings'

# Every settings row is as tall as the next: the Theme, Language and Layout controls (each centred in its
# row) are equally spaced. Scrolled to the end of the page, so all three are on screen.
(FindId 'SettingsPanel').GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern).SetScrollPercent(-1, 100); Start-Sleep 1
$resetLayout = Wait-Find 'Reset layout' 'Button'
$centres = (FindId 'ThemeBox'), (FindId 'LanguageBox'), $resetLayout | ForEach-Object { $r = $_.Current.BoundingRectangle; $r.Top + $r.Height / 2 }
# (Layout's longer caption may wrap and add a few pixels; the spacing kept for a hidden note added 12 and more.)
Check ([math]::Abs(($centres[1] - $centres[0]) - ($centres[2] - $centres[1])) -le 8) "settings rows are the same height ($($centres -join ', '))"
$theme = FindId 'ThemeBox'
$theme.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
Start-Sleep 1
Select-Item (Wait-Find 'Light' 'ListItem')
Check ($null -ne $theme) 'theme can be chosen'

Invoke (Wait-Find 'Reset layout' 'Button')
Check ((FindId 'PageTitle').Current.Name -eq 'To listen' -and $null -ne (Wait-Find 'Find an album' 'Edit')) 'Reset layout shows the original view'
$coverState = (Wait-Find 'Cover view*').GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
Check ($coverState -eq 'Off') "reset layout goes back to the list view ($coverState)"
Stop-App

$uiFile = Get-Content (Join-Path $data 'ui.json') -Raw | ConvertFrom-Json
Check ($uiFile.Theme -eq 'light' -and $uiFile.TourSeen -eq $true) "theme saved, tour still seen (theme: $($uiFile.Theme))"
$settingsFile = Get-Content (Join-Path $data 'settings.json') -Raw | ConvertFrom-Json
Check ($settingsFile.TidalClientId -eq 'test-client-id' -and $settingsFile.TidalClientSecret -eq 'test-secret') 'Tidal keys saved'

# ── Language: Español, applied by restarting from the button ──
Start-App
Select-Item (Find 'Settings*' 'ListItem')
Check ($null -eq (Find 'Restart Queueify' 'Button')) 'no restart offered while the language is unchanged'
$languageBox = FindId 'LanguageBox'
# On screen first (focus scrolls to it): a dropdown below the window's edge doesn't open.
$languageBox.SetFocus(); Start-Sleep -Milliseconds 500
$languageBox.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
Start-Sleep 1
Select-Item (Wait-Find 'Español' 'ListItem')
$restart = Wait-Find 'Restart Queueify' 'Button'
Check ($null -ne $restart) 'choosing a language offers a restart'
$oldId = $script:proc.Id
Invoke $restart
for ($i = 0; $i -lt 40; $i++) {
    $next = Get-AppProcess | Where-Object { $_.Id -ne $oldId -and $_.MainWindowHandle -ne 0 }
    if ($next) { break }
    Start-Sleep -Milliseconds 500
}
Check ($null -ne $next -and (Get-Process -Id $oldId -ErrorAction SilentlyContinue) -eq $null) 'Queueify restarted itself'
if ($next) {
    Start-Sleep 3
    $script:proc = $next | Select-Object -First 1
    $script:root = $A::FromHandle($script:proc.MainWindowHandle)
    Check ((FindId 'PageTitle').Current.Name -eq 'Para escuchar') "in Spanish after the restart: $((FindId 'PageTitle').Current.Name)"
    Check ($null -ne (Wait-Find 'Configuración*' 'ListItem') -and $null -ne (Wait-Find 'Buscar un álbum' 'Edit')) 'navigation and fields are in Spanish'
    $toggle = All | Where-Object { $_.Current.AutomationId -eq 'TogglePaneButton' } | Select-Object -First 1
    Check ($toggle.Current.Name -notlike '*Navigation*') "WinUI's own texts follow the app language too: $($toggle.Current.Name)"
    Stop-App
}

$crash = Join-Path $data 'crash.log'
Check (-not (Test-Path $crash)) 'no crash log (includes unobserved background task errors)'
if (Test-Path $crash) { Get-Content $crash | Select-Object -First 20 }

}
catch {
    Check $false "test stopped with an error: $_"
    Save-Evidence 'app' $_
}
finally {
    Stop-TestApp
    Restore-Data
    Start-Sleep 1
    Remove-Item $env:LOCALAPPDATA -Recurse -Force -ErrorAction SilentlyContinue
    $env:LOCALAPPDATA = $realLocalAppData
}

"`n$script:failures failure(s)"
exit $script:failures
