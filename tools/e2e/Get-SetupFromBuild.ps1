<#
.SYNOPSIS
    Downloads the setup programs the CI build made for one commit, and checks them before
    the end-to-end tests may use them.

.DESCRIPTION
    1. Finds the newest successful CI run for the commit (HEAD by default) on GitHub.
    2. Downloads its "setup" artifact and checks the archive against the SHA-256 digest
       GitHub recorded when the build uploaded it.
    3. Extracts it into an empty folder and checks that it holds exactly the files the
       build recorded in version.txt and older.txt, and nothing else.
    4. Checks that each setup program says the version the build recorded for it.

    Only when every check passes does the folder go to Invoke-E2E.ps1 -Setup, which copies
    it to the test machine; the test machine checks the files and versions once more
    before it runs anything. Nothing here runs a setup program.

    Needs GH_TOKEN for an account that can read the repository's Actions artifacts.

.EXAMPLE
    ./tools/e2e/Get-SetupFromBuild.ps1
#>
[CmdletBinding()]
param(
    [string]$Commit,
    [string]$Repository = 'xmoxd/BastionTweaker',
    [string]$Output
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $Commit) { $Commit = (git -C $root rev-parse HEAD).Trim() }
if (-not $Output) { $Output = Join-Path $root 'artifacts\setup-build' }
if (-not $env:GH_TOKEN) { throw 'Set GH_TOKEN first, for an account that can read this repository.' }

function Get-Api([string]$Path) {
    $json = gh api $Path
    if ($LASTEXITCODE -ne 0) { throw "GitHub refused $Path." }
    return ($json | Out-String | ConvertFrom-Json)
}

function Get-Sha256([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-ProductVersion([string]$Path) {
    # Inno Setup pads the strings in the version resource with spaces.
    return "$([Diagnostics.FileVersionInfo]::GetVersionInfo($Path).ProductVersion)".Trim([char[]]@(' ', [char]0))
}

# 1. The newest successful CI run for exactly this commit.
$runs = Get-Api "repos/$Repository/actions/runs?head_sha=$Commit&status=success&per_page=50"
$run = @($runs.workflow_runs | Where-Object { $_.name -eq 'CI' } | Sort-Object { [datetime]$_.created_at } -Descending)[0]
if (-not $run) { throw "No successful CI run for $Commit yet." }
Write-Host "CI run $($run.id) for $Commit ($($run.html_url))"

# 2. The artifact, against the digest GitHub recorded at upload.
$artifact = @((Get-Api "repos/$Repository/actions/runs/$($run.id)/artifacts").artifacts | Where-Object { $_.name -eq 'setup' -and -not $_.expired })[0]
if (-not $artifact) { throw "CI run $($run.id) has no setup artifact." }
if ($artifact.digest -notmatch '^sha256:([0-9a-f]{64})$') { throw "GitHub recorded no SHA-256 digest for artifact $($artifact.id)." }
$expectedDigest = $Matches[1]

if (Test-Path -LiteralPath $Output) { Remove-Item -LiteralPath $Output -Recurse -Force }
$download = Join-Path $Output 'download'
$files = Join-Path $Output 'setup'
New-Item -ItemType Directory -Force $download, $files | Out-Null
$archive = Join-Path $download 'setup.zip'
$headers = @{ Authorization = "Bearer $env:GH_TOKEN"; Accept = 'application/vnd.github+json'; 'X-GitHub-Api-Version' = '2022-11-28' }
Invoke-WebRequest -Uri $artifact.archive_download_url -Headers $headers -OutFile $archive -UseBasicParsing
$digest = Get-Sha256 $archive
if ($digest -ne $expectedDigest) { throw "The downloaded artifact is $digest, but the build recorded $expectedDigest." }
Write-Host "Artifact $($artifact.id) matches the digest the build recorded: $digest"

# 3. Exactly the files the build recorded, and nothing more.
Expand-Archive -LiteralPath $archive -DestinationPath $files
function Read-Note([string]$Name) {
    $path = Join-Path $files $Name
    if (-not (Test-Path -LiteralPath $path)) { throw "The artifact has no $Name." }
    $value = (Get-Content -LiteralPath $path -Raw).Trim()
    if ($value -notmatch '^\d+\.\d+\.\d+$') { throw "$Name says '$value', which is not a version." }
    return $value
}
$version = Read-Note 'version.txt'
$older = Read-Note 'older.txt'
$expected = [ordered]@{
    "BastionTweaker-$version-setup-x64.exe" = $version
    "BastionTweaker-$version-setup-arm64.exe" = $version
    "BastionTweaker-$older-setup-x64.exe" = $older
}
$allowed = @($expected.Keys) + 'version.txt', 'older.txt'
foreach ($file in Get-ChildItem -LiteralPath $files -Recurse -File) {
    if ($file.DirectoryName -ne (Resolve-Path -LiteralPath $files).Path) { throw "The artifact has a file in a subfolder: $($file.Name)" }
    if ($allowed -notcontains $file.Name) { throw "The artifact has a file the build did not record: $($file.Name)" }
}
foreach ($name in $allowed) {
    if (-not (Test-Path -LiteralPath (Join-Path $files $name))) { throw "The artifact has no $name." }
}

# 4. The versions the build recorded, in the files themselves.
foreach ($name in $expected.Keys) {
    $found = Get-ProductVersion (Join-Path $files $name)
    if ($found -ne $expected[$name]) { throw "$name says version $found, not $($expected[$name])." }
}

Remove-Item -LiteralPath $download -Recurse -Force
@(
    "commit $Commit"
    "run $($run.id)"
    "artifact $($artifact.id) sha256:$digest"
    "version $version, older $older"
) | Set-Content -Encoding ascii (Join-Path $Output 'checked.txt')
Write-Host "Checked: setup $version and older setup $older, in $files"
