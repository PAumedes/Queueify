# For a suite that stopped on an error: where it stopped, a picture of the screen and the window's controls,
# which the error alone doesn't tell on a machine nobody is looking at (a hosted runner).
function Save-Evidence([string]$Suite, $ErrorRecord) {
    $ErrorRecord.InvocationInfo.PositionMessage
    $ErrorRecord.ScriptStackTrace
    try {
        $folder = Join-Path $PSScriptRoot '..\..\TestResults'
        New-Item -ItemType Directory -Force $folder | Out-Null
        Add-Type -AssemblyName System.Drawing, System.Windows.Forms
        $screen = [System.Windows.Forms.SystemInformation]::VirtualScreen
        "Screen $($screen.Width)x$($screen.Height), window $($script:root.Current.BoundingRectangle)"
        $picture = New-Object System.Drawing.Bitmap $screen.Width, $screen.Height
        $graphics = [System.Drawing.Graphics]::FromImage($picture)
        $graphics.CopyFromScreen($screen.Location, [System.Drawing.Point]::Empty, $screen.Size)
        $picture.Save((Join-Path $folder "$Suite.png"))
        $graphics.Dispose(); $picture.Dispose()
        $all = $script:root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($element in $all) {
            $c = $element.Current
            if ($c.Name -or $c.AutomationId) {
                "  $($c.ControlType.ProgrammaticName -replace 'ControlType\.') '$($c.Name)' #$($c.AutomationId) offscreen=$($c.IsOffscreen) [$($c.BoundingRectangle)]"
            }
        }
    }
    catch { "Couldn't save all the evidence: $_" }
}
