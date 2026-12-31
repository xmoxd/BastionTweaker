<#
.SYNOPSIS
    Takes the README pictures of every page, in light and dark, from the sample data mode.

.DESCRIPTION
    Starts Bastion with --sample-data, so every page shows the fictional PC and nothing on
    this machine is read or changed, and without administrator rights. It opens each page
    through its automation id and saves <page>-<theme>.png in the output folder, using
    PrintWindow on Bastion's own window, so nothing else on the screen can end up in a
    picture. Only navigation, Scan and the theme options are ever pressed.

    The Release workflow runs it and attaches the pictures to the release, and the README
    links to the latest release's copies. Pictures are never committed.

.EXAMPLE
    ./tools/capture-screenshots.ps1 -App artifacts/BastionTweaker-win-x64/BastionTweaker.exe -Output artifacts/screenshots
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$App,
    [Parameter(Mandatory = $true)][string]$Output,
    [ValidateSet('light', 'dark')][string[]]$Themes = @('light', 'dark'),
    [int]$StartTimeoutSeconds = 60,
    [string[]]$Only = @()
)

$ErrorActionPreference = 'Stop'

# The page names are the picture names; the README block lists the same pages. A tab is
# reached through its navigation item first, so a value lists the ids to press in order.
$pages = [ordered]@{
    'home'         = 'NavHome'
    'clean'        = 'NavClean,TabCleanUp'
    'startup'      = 'NavApps,NavStartup'
    'services'     = 'NavOptimize,NavServices'
    'apps'         = 'NavApps,TabInstalledApps'
    'built-in-apps' = 'NavApps,TabBuiltInApps'
    'tweaks'       = 'NavOptimize,NavTweaks'
    'gaming'       = 'NavOptimize,NavGaming'
    'memory'       = 'NavOptimize,NavMemory'
    'health'       = 'NavHome,HomeTrendsDetails'
    'locked-files' = 'NavClean,NavUnlock'
    'history'      = 'NavHistory'
    'vault'        = 'NavVault'
    'subscriptions' = 'NavSubscriptions'
    'settings'     = 'SettingsItem'
}
if ($Only.Count -gt 0) {
    $chosen = [ordered]@{}
    # powershell -File passes "a,b" as one string, so the names are split here too.
    foreach ($name in ($Only -split ',')) {
        if (-not $pages.Contains($name)) { throw "There is no page called '$name'." }
        $chosen[$name] = $pages[$name]
    }
    $pages = $chosen
}
$themeOptions = @{ 'light' = 'ThemeLight'; 'dark' = 'ThemeDark' }
$pageSettleMilliseconds = 2500
$minimumColours = 6

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -Namespace BastionCapture -Name Native -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out RECT rect);
[DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
[DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out RECT value, int size);
public struct RECT { public int Left, Top, Right, Bottom; }
'@
[BastionCapture.Native]::SetProcessDPIAware() | Out-Null
$automation = [System.Windows.Automation.AutomationElement]

function Find-ById([System.Windows.Automation.AutomationElement]$root, [string]$id, [int]$timeoutSeconds = 15) {
    $condition = New-Object System.Windows.Automation.PropertyCondition($automation::AutomationIdProperty, $id)
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)
    do {
        $element = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($element) { return $element }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    throw "Bastion has no element with the automation id '$id'."
}

function Invoke-Element([System.Windows.Automation.AutomationElement]$element) {
    $pattern = $null
    if ($element.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pattern)) { $pattern.Select(); return }
    if ($element.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) { $pattern.Invoke(); return }
    throw "The element '$($element.Current.AutomationId)' cannot be pressed."
}

# PrintWindow draws the window even when something covers it. The visible frame is
# smaller than the window rectangle by the invisible resize border, which is cropped off.
function Save-Window([IntPtr]$window, [string]$path) {
    $outer = New-Object BastionCapture.Native+RECT
    $frame = New-Object BastionCapture.Native+RECT
    [BastionCapture.Native]::GetWindowRect($window, [ref]$outer) | Out-Null
    if ([BastionCapture.Native]::DwmGetWindowAttribute($window, 9, [ref]$frame, 16) -ne 0) { $frame = $outer }
    $bitmap = New-Object System.Drawing.Bitmap ($outer.Right - $outer.Left), ($outer.Bottom - $outer.Top)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $dc = $graphics.GetHdc()
    $printed = [BastionCapture.Native]::PrintWindow($window, $dc, 2)
    $graphics.ReleaseHdc($dc)
    $graphics.Dispose()
    if (-not $printed) { $bitmap.Dispose(); throw "PrintWindow could not draw Bastion's window for $path." }
    $crop = New-Object System.Drawing.Rectangle ($frame.Left - $outer.Left), ($frame.Top - $outer.Top), ($frame.Right - $frame.Left), ($frame.Bottom - $frame.Top)
    $cropped = $bitmap.Clone($crop, $bitmap.PixelFormat)
    $bitmap.Dispose()
    if (Test-Blank $cropped) { $cropped.Dispose(); throw "The picture for $path came out blank: the window was not drawn." }
    $cropped.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $cropped.Dispose()
}

# A window the build machine could not draw comes out as one flat colour. A drawn page
# has text, icons and cards, so a grid of samples finds many colours in it.
function Test-Blank([System.Drawing.Bitmap]$picture) {
    $colours = New-Object 'System.Collections.Generic.HashSet[int]'
    for ($x = 1; $x -lt 40; $x++) {
        for ($y = 1; $y -lt 40; $y++) {
            [void]$colours.Add($picture.GetPixel([int]($picture.Width * $x / 40), [int]($picture.Height * $y / 40)).ToArgb())
        }
    }
    return $colours.Count -lt $minimumColours
}

$appPath = (Resolve-Path $App).Path
New-Item -ItemType Directory -Force $Output | Out-Null
$outputPath = (Resolve-Path $Output).Path

# Sample data mode needs no administrator rights; this keeps Windows from asking for them.
$env:__COMPAT_LAYER = 'RunAsInvoker'
$process = Start-Process $appPath -ArgumentList '--sample-data' -PassThru
try {
    $deadline = (Get-Date).AddSeconds($StartTimeoutSeconds)
    do {
        Start-Sleep -Milliseconds 500
        $process.Refresh()
        if ($process.HasExited) { throw "Bastion exited with code $($process.ExitCode) before showing its window." }
    } while ($process.MainWindowHandle -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline)
    $window = $process.MainWindowHandle
    if ($window -eq [IntPtr]::Zero) { throw "Bastion showed no window within $StartTimeoutSeconds seconds." }
    $root = $automation::FromHandle($window)
    Find-ById $root 'NavHome' $StartTimeoutSeconds | Out-Null

    $saved = @()
    foreach ($theme in $Themes) {
        Invoke-Element (Find-ById $root 'SettingsItem')
        Invoke-Element (Find-ById $root $themeOptions[$theme])
        Start-Sleep -Milliseconds $pageSettleMilliseconds

        foreach ($page in $pages.Keys) {
            foreach ($id in ($pages[$page] -split ',')) {
                Invoke-Element (Find-ById $root $id)
                Start-Sleep -Milliseconds $pageSettleMilliseconds
            }

            # Clean shows its results only after a scan of the fictional PC. "Clean now" is
            # waited for, never pressed.
            if ($page -eq 'clean') {
                $results = New-Object System.Windows.Automation.PropertyCondition($automation::AutomationIdProperty, 'CleanNow')
                if (-not $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $results)) {
                    Invoke-Element (Find-ById $root 'CleanScan')
                    Find-ById $root 'CleanNow' 60 | Out-Null
                    Start-Sleep -Milliseconds $pageSettleMilliseconds
                }
            }

            $file = Join-Path $outputPath "$page-$theme.png"
            Save-Window $window $file
            $saved += $file
            Write-Host "Saved $file"
        }
    }

    Write-Host "Saved $($saved.Count) pictures in $outputPath."
}
finally {
    if (-not $process.HasExited) {
        $process.CloseMainWindow() | Out-Null
        if (-not $process.WaitForExit(15000)) { Stop-Process -Id $process.Id -Force }
    }
}
