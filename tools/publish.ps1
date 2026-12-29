<#
.SYNOPSIS
    Publishes the app and the agent into one portable folder and embeds the build's file
    list in the app, so an installed copy can check every one of its files.

.DESCRIPTION
    1. Publishes the agent and the app, self-contained, into the output folder, adds the
       Visual C++ runtime file libsodium needs, and copies the license, readme and
       changelog next to them.
    2. Writes the SHA-256 of every file there but BastionTweaker.dll and the .pdb files, in the
       "<sha256>  <relative path>" form sha256sum writes.
    3. Publishes the app again with that list embedded, into a folder of its own, and
       copies only the new BastionTweaker.dll over the first one. Nothing else changes, so the
       list still describes every other file.
    4. Checks every listed file against the list, and fails if any differs.

.PARAMETER Version
    Builds the app as this version instead of the one in Directory.Build.props. The CI
    build uses it for an older copy of the same code, to test upgrading with the setup
    program and refusing to go back to an older version.

.EXAMPLE
    ./tools/publish.ps1 -Platform x64 -Rid win-x64 -Output artifacts/BastionTweaker-win-x64
#>
param(
    [ValidateSet('x64', 'ARM64')][string]$Platform = 'x64',
    [ValidateSet('win-x64', 'win-arm64')][string]$Rid = 'win-x64',
    [Parameter(Mandatory = $true)][string]$Output,
    [string]$Configuration = 'Release',
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Invoke-Publish([string]$Project, [string]$Destination, [string[]]$Extra = @()) {
    if ($Version) { $Extra = @($Extra) + "-p:Version=$Version" }
    dotnet publish $Project -c $Configuration "-p:Platform=$Platform" -r $Rid --self-contained true -o $Destination @Extra
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish $Project failed." }
}

function Get-RelativeFiles([string]$Folder) {
    $full = (Resolve-Path $Folder).Path.TrimEnd('\')
    Get-ChildItem -LiteralPath $full -Recurse -File | ForEach-Object {
        [pscustomobject]@{ Full = $_.FullName; Relative = $_.FullName.Substring($full.Length + 1) }
    }
}

# libsodium.dll, which the vault uses through NSec, imports VCRUNTIME140.dll. A Windows
# without the Visual C++ redistributable has no such file, and the vault then cannot load
# its cryptography. Microsoft lets an app carry that file in its own folder, so the newest
# copy from the Visual Studio redistributable folder goes next to BastionTweaker.exe.
function Copy-VCRuntime([string]$Destination) {
    $architecture = if ($Platform -eq 'ARM64') { 'arm64' } else { 'x64' }
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path $vswhere)) { throw 'vswhere.exe is missing, so the Visual C++ runtime libsodium needs cannot be found.' }
    $found = & $vswhere -latest -products * -find "VC\Redist\MSVC\*\$architecture\Microsoft.VC*.CRT\vcruntime140.dll"
    $newest = $found | Where-Object { $_ } | Sort-Object { [version](Get-Item -LiteralPath $_).VersionInfo.FileVersionRaw } | Select-Object -Last 1
    if (-not $newest) { throw "No $architecture vcruntime140.dll was found in Visual Studio's redistributable folder. Install the C++ build tools." }
    Copy-Item -LiteralPath $newest -Destination (Join-Path $Destination 'vcruntime140.dll') -Force
    Write-Host "Copied $newest"
}

if (Test-Path $Output) { Remove-Item -Recurse -Force $Output }
Invoke-Publish 'src/Bastion.Agent/Bastion.Agent.csproj' $Output
Invoke-Publish 'src/Bastion.Background/Bastion.Background.csproj' $Output
Invoke-Publish 'src/Bastion.App/Bastion.App.csproj' $Output
# CHANGELOG.md exists only in a release run, which writes it before publishing.
Copy-Item LICENSE, README.md $Output
if (Test-Path CHANGELOG.md) { Copy-Item CHANGELOG.md $Output }
Copy-VCRuntime $Output

$intermediate = Join-Path $root "obj/publish/$Rid"
New-Item -ItemType Directory -Force $intermediate | Out-Null
$manifest = Join-Path $intermediate 'integrity.txt'
$lines = Get-RelativeFiles $Output |
    Where-Object { $_.Relative -ne 'BastionTweaker.dll' -and $_.Relative -notlike '*.pdb' } |
    Sort-Object Relative |
    ForEach-Object { "$((Get-FileHash -LiteralPath $_.Full -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Relative.Replace('\', '/'))" }
[IO.File]::WriteAllLines($manifest, [string[]]$lines, [Text.UTF8Encoding]::new($false))

$second = Join-Path $intermediate 'app'
if (Test-Path $second) { Remove-Item -Recurse -Force $second }
Invoke-Publish 'src/Bastion.App/Bastion.App.csproj' $second @("-p:BastionIntegrityManifest=$manifest")
Copy-Item -LiteralPath (Join-Path $second 'BastionTweaker.dll') -Destination (Join-Path $Output 'BastionTweaker.dll') -Force
if (Test-Path (Join-Path $second 'BastionTweaker.pdb')) { Copy-Item -LiteralPath (Join-Path $second 'BastionTweaker.pdb') -Destination (Join-Path $Output 'BastionTweaker.pdb') -Force }

$failures = foreach ($line in [IO.File]::ReadAllLines($manifest)) {
    $hash, $relative = $line -split '  ', 2
    $path = Join-Path $Output $relative.Replace('/', '\')
    if (-not (Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash) { $relative }
}
if ($failures) { throw "These files no longer match the embedded list: $($failures -join ', ')" }
Write-Host "Published $Rid to $Output with $($lines.Count) files listed."
