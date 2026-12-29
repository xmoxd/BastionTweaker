<#
.SYNOPSIS
    Builds what the end-to-end tests need into .e2e\build: the app as a release package,
    the test runner and a copy of git.

.DESCRIPTION
    Invoke-E2E.ps1 runs this before every run. To run the tests inside a test machine
    without Hyper-V, run it on any PC with the .NET SDK, copy .e2e\build into the test
    machine and start Run-E2E.ps1 there. Nothing here changes this PC: it only writes
    under .e2e\build, which git ignores.

    If an antivirus removes the runner after it is built, the script stops and says so; it
    never changes any security setting.

    With -AppZip, the app is not built: the zip given, such as a release downloaded from
    GitHub, is extracted in its place, so the tests run against exactly that package.
#>
[CmdletBinding()]
param(
    [string]$Output = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) '.e2e\build'),
    [string]$AppZip
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Write-Step([string]$message) {
    Write-Host "[build] $message"
}

if (Test-Path $Output) { Remove-Item $Output -Recurse -Force }
New-Item -ItemType Directory -Force $Output | Out-Null

if ($AppZip) {
    Write-Step "Extracting the given package instead of building the app: $(Split-Path -Leaf $AppZip)"
    [System.IO.Compression.ZipFile]::ExtractToDirectory($AppZip, (Join-Path $Output 'app'))
    if (-not (Test-Path (Join-Path $Output 'app\BastionTweaker.exe'))) { throw 'The package has no BastionTweaker.exe at its top level.' }
}
else {
    Write-Step 'Publishing Bastion as a release package (x64)'
    & (Join-Path $repository 'tools\publish.ps1') -Platform x64 -Rid win-x64 -Output (Join-Path $Output 'app')
    if ($LASTEXITCODE -ne 0) { throw 'Publishing Bastion failed.' }
}

Write-Step 'Publishing the end-to-end runner (x64, self-contained)'
& dotnet publish (Join-Path $repository 'tests\Bastion.EndToEnd\Bastion.EndToEnd.csproj') -c Release -r win-x64 --self-contained -p:Platform=x64 -o (Join-Path $Output 'runner') -nologo -v:q
if ($LASTEXITCODE -ne 0) { throw 'Publishing the end-to-end runner failed.' }

# An antivirus may remove a test program shortly after it is written. Look again after
# a pause; if it is gone, stop: nothing here adds exclusions or changes security settings.
Start-Sleep -Seconds 5
$runner = Join-Path $Output 'runner\Bastion.EndToEnd.exe'
if (-not (Test-Path $runner)) {
    throw "The end-to-end runner was removed after it was built ($runner). An antivirus probably blocked it. Stopping without changing any security setting."
}

Write-Step 'Copying git for the test machine'
# Git for Windows puts git.exe in cmd, mingw64\bin and bin; a shell such as Git Bash finds
# one of the inner ones first. The copy needs the installation root, the folder that
# holds cmd\git.exe, which the runner puts on PATH.
$gitExe = (Get-Command git.exe -ErrorAction Stop).Source
$gitRoot = Split-Path -Parent $gitExe
while ($gitRoot -and -not (Test-Path (Join-Path $gitRoot 'cmd\git.exe'))) { $gitRoot = Split-Path -Parent $gitRoot }
if (-not $gitRoot) { throw "No Git installation with cmd\git.exe was found above $gitExe." }
$gitOut = Join-Path $Output 'git'
foreach ($part in 'cmd', 'etc', 'mingw64', 'ucrt64', 'clangarm64') {
    $source = Join-Path $gitRoot $part
    if (Test-Path $source) {
        & robocopy.exe $source (Join-Path $gitOut $part) /E /NFL /NDL /NJH /NJS /NP /XD doc /XD html | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Copying git ($part) failed." }
    }
}
$global:LASTEXITCODE = 0

Write-Step 'Copying the scripts the test machine runs'
New-Item -ItemType Directory -Force (Join-Path $Output 'tools') | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'Initialize-E2EGuest.ps1'), (Join-Path $PSScriptRoot 'Clear-E2EGuest.ps1'), (Join-Path $PSScriptRoot 'Run-E2E.ps1') (Join-Path $Output 'tools')

Write-Step 'Packing'
$package = Join-Path (Split-Path -Parent $Output) 'package.zip'
if (Test-Path $package) { Remove-Item $package -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory($Output, $package, [System.IO.Compression.CompressionLevel]::Fastest, $false)
Write-Step ("Package ready: {0:N0} MB" -f ((Get-Item $package).Length / 1MB))
