<#
.SYNOPSIS
    Builds the setup program, BastionTweaker-<version>-setup-<arch>.exe, from a folder
    tools/publish.ps1 wrote.

.DESCRIPTION
    1. Finds Inno Setup's compiler in -InnoFolder. When it is not there, downloads the
       pinned Inno Setup release from its official GitHub release, checks its SHA-256 and
       its Authenticode signature (valid, signed by Pyrsys B.V., the publisher of Inno
       Setup, with the pinned certificate), and installs it into -InnoFolder only, for
       this user, without touching the rest of the machine.
    2. Compiles installer/BastionTweaker.iss for the version and architecture.
    3. Checks the setup program carries the version and product name.

    Meant for the build machine; never run the setup program it makes on a developer's own
    computer.

.EXAMPLE
    ./tools/build-setup.ps1 -Version 0.6.0 -Arch x64 -SourceDir publish/BastionTweaker-0.6.0-win-x64 -OutputDir dist -InnoFolder $env:RUNNER_TEMP/InnoSetup
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [ValidateSet('x64', 'arm64')][string]$Arch = 'x64',
    [Parameter(Mandatory = $true)][string]$SourceDir,
    [Parameter(Mandatory = $true)][string]$OutputDir,
    [Parameter(Mandatory = $true)][string]$InnoFolder
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

# Inno Setup 7.1.1. jrsoftware publishes no hashes, so this one was taken from the release
# file and checked against its signature when the version was chosen. To move to another
# version, change all four values together.
$innoVersion = '7.1.1'
$innoUrl = 'https://github.com/jrsoftware/issrc/releases/download/is-7_1_1/innosetup-7.1.1-x64.exe'
$innoSha256 = '8a5a6711c3766a6e5fb74f280ba0e3551e719ce94538d901fdbd1f8f9920b3f0'
$innoSignerThumbprint = 'E0AB19C8D38CBF9C44709925122A7A02F8C70CB7'

function Get-InnoCompiler([string]$Folder) {
    $compiler = Join-Path $Folder 'ISCC.exe'
    if (Test-Path -LiteralPath $compiler) { return $compiler }

    New-Item -ItemType Directory -Force $Folder | Out-Null
    $download = Join-Path (Split-Path -Parent $Folder) "innosetup-$innoVersion.exe"
    Write-Host "Downloading Inno Setup $innoVersion"
    Invoke-WebRequest -Uri $innoUrl -OutFile $download -UseBasicParsing

    $hash = (Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $innoSha256) { throw "The Inno Setup download has SHA-256 $hash, not the pinned $innoSha256. It was not run." }

    $signature = Get-AuthenticodeSignature -LiteralPath $download
    if ($signature.Status -ne 'Valid') { throw "The Inno Setup download's signature is $($signature.Status). It was not run." }
    if ($signature.SignerCertificate.Thumbprint -ne $innoSignerThumbprint) { throw "The Inno Setup download is signed by $($signature.SignerCertificate.Subject), not the pinned certificate. It was not run." }

    # /CURRENTUSER and /PORTABLE=1: into this folder only, with no uninstall entry.
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', '/CURRENTUSER', '/PORTABLE=1', "/DIR=`"$Folder`"")
    $process = Start-Process -FilePath $download -ArgumentList $arguments -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "Installing Inno Setup ended with $($process.ExitCode)." }
    if (-not (Test-Path -LiteralPath $compiler)) { throw "Inno Setup installed, but $compiler is missing." }
    return $compiler
}

$source = (Resolve-Path $SourceDir).Path
if (-not (Test-Path -LiteralPath (Join-Path $source 'BastionTweaker.exe'))) { throw "$source has no BastionTweaker.exe. Run tools/publish.ps1 first." }
New-Item -ItemType Directory -Force $OutputDir | Out-Null
$output = (Resolve-Path $OutputDir).Path

$iscc = Get-InnoCompiler ([IO.Path]::GetFullPath($InnoFolder))
& $iscc "/DAppVersion=$Version" "/DArch=$Arch" "/DSourceDir=$source" "/DOutputDir=$output" /Qp installer/BastionTweaker.iss
if ($LASTEXITCODE -ne 0) { throw "The setup program did not compile ($LASTEXITCODE)." }

$setup = Join-Path $output "BastionTweaker-$Version-setup-$Arch.exe"
if (-not (Test-Path -LiteralPath $setup)) { throw "$setup was not written." }
$info = (Get-Item -LiteralPath $setup).VersionInfo
# Inno Setup pads the strings in the version resource with spaces; Windows shows them trimmed.
$padding = [char[]]@(' ', [char]0)
$productName = "$($info.ProductName)".Trim($padding)
$productVersion = "$($info.ProductVersion)".Trim($padding)
if ($productName -ne 'Bastion Tweaker') { throw "The setup program's product name is '$productName'." }
if ($productVersion -ne $Version) { throw "The setup program's version is '$productVersion', not $Version." }
Write-Host "Built $setup ($((Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()))"
