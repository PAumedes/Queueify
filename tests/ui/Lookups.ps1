# The window lookups every UI suite uses. They read the suite's $script:root, the window under test.

# FindAll can throw while the window is changing (a card opening); it works a moment later.
function All {
    for ($try = 1; ; $try++) {
        try {
            return $script:root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        }
        catch { if ($try -ge 5) { throw }; Start-Sleep -Milliseconds 300 }
    }
}
# One look: for what is already there, or may or must be absent.
function Find([string]$name, [string]$type = '*') {
    All | Where-Object { $_.Current.Name -like $name -and $_.Current.ControlType.ProgrammaticName -like "ControlType.$type" } | Select-Object -First 1
}
# FindId and Wait-Find are only for what a check expects to be there: right after a click, a key or focus
# scrolling the page, the tree can be without it for a moment.
function FindId([string]$id) {
    for ($try = 1; ; $try++) {
        $found = All | Where-Object { $_.Current.AutomationId -eq $id } | Select-Object -First 1
        if ($found -or $try -ge 10) { return $found }
        Start-Sleep -Milliseconds 300
    }
}
function Wait-Find([string]$name, [string]$type = '*', [int]$seconds = 15) {
    for ($i = 0; $i -lt $seconds * 2; $i++) { $el = Find $name $type; if ($el) { return $el }; Start-Sleep -Milliseconds 500 }
    $null
}
