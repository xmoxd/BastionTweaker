<#
.SYNOPSIS
    Fails when the repository tracks a picture, build output or personal data.

.DESCRIPTION
    Build output never belongs in the repository, and neither do pictures, apart from the
    ones the app needs to build, in src/Bastion.App/Assets, and the one README picture,
    docs/images/home.png.

    It also fails on anything that would identify a person or a PC:
    - an absolute path under C:\Users\ whose user name is not one of the sample names
      (alex, Contoso, Fabrikam) or a folder Windows creates itself (Public, Default,
      All Users);
    - an email address that is not a GitHub private (noreply) address, apart from
      addresses at domains reserved for examples (example.com, example.org, example.net,
      *.example, *.invalid) and the sample companies (contoso.com, fabrikam.com);
    - a commit whose author or committer address is not a GitHub private address. GitHub
      itself commits as noreply at github.com when you merge or edit on the website, so that
      address is accepted as committer only.
    - the project's old GitHub account name, in any tracked file, in any case.

    A hit is reported by file and line or by commit, never with the value, so the check
    cannot repeat what it found in a public log. Run from anywhere inside the repository;
    CI runs it on every push, on a full clone so that every commit is checked.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$allowedPictureFolder = 'src/Bastion.App/Assets/'
$allowedPicture = 'docs/images/home.png'
$pictureExtensions = '.png', '.jpg', '.jpeg', '.gif', '.bmp', '.webp', '.ico', '.svg', '.tif', '.tiff', '.heic', '.avif'
$outputExtensions = '.dll', '.exe', '.pdb', '.zip', '.7z', '.nupkg', '.snupkg', '.msi', '.msix', '.appx'
$outputFolders = 'bin', 'obj', 'artifacts', '.e2e', 'TestResults', '.vs'

# Sample user names and the profile folders Windows creates itself. "Default User" and
# "All Users" are read up to the space, so "Default" and "All" stand for them.
$allowedUserNames = 'alex', 'contoso', 'fabrikam', 'public', 'default', 'all'
$userPathPattern = '[A-Za-z]:(?:\\\\|\\|/)+Users(?:\\\\|\\|/)+[^\\/\s\x22\x27\x60<>|:*?]+'
$userNamePattern = 'Users(?:\\\\|\\|/)+(?<name>[^\\/\s\x22\x27\x60<>|:*?]+)$'
$emailPattern = '[A-Za-z0-9._%+\[\]-]+@(?:[A-Za-z0-9-]+\.)+[A-Za-z]{2,}'
$privateAddressPattern = '^(?:[0-9]+\+)?[A-Za-z0-9-]+(?:\[bot\])?@users\.noreply\.github\.com$'
$sampleAddressPattern = '@(?:(?:[A-Za-z0-9-]+\.)*(?:example\.com|example\.org|example\.net|contoso\.com|fabrikam\.com)|(?:[A-Za-z0-9-]+\.)*[A-Za-z0-9-]+\.(?:example|invalid))$'
# Built from parts, so that this file does not hold an address the check would refuse.
$gitHubWebCommitter = 'noreply' + [char]0x40 + 'github.com'
# The project's old GitHub account name, built from parts for the same reason.
$oldAccountName = 'mal' + 'sabi'

$root = (& git rev-parse --show-toplevel).Trim()
$files = & git -C $root ls-files
if ($LASTEXITCODE -ne 0) { throw 'git ls-files failed.' }

# Runs git grep for one pattern over the tracked text files and returns "file:line:match"
# lines. Exit code 1 only means nothing matched.
function Find-TrackedText([string] $pattern) {
    $found = & git -C $root grep -I -n -o -i -P -e $pattern
    if ($LASTEXITCODE -gt 1) { throw 'git grep failed.' }
    return @($found)
}

function Split-Hit([string] $hit) {
    $parts = $hit.Split(':', 3)
    return [pscustomobject]@{ Place = "$($parts[0]):$($parts[1])"; Value = $parts[2] }
}

function Test-PrivateAddress([string] $address) {
    return $address -match $privateAddressPattern
}

$problems = New-Object System.Collections.Generic.List[string]

foreach ($file in $files) {
    $extension = [System.IO.Path]::GetExtension($file).ToLowerInvariant()
    $folders = $file.Split('/') | Select-Object -SkipLast 1

    if ($pictureExtensions -contains $extension -and -not $file.StartsWith($allowedPictureFolder, [System.StringComparison]::Ordinal) -and $file -cne $allowedPicture) {
        $problems.Add("$file - a picture outside $allowedPictureFolder (only $allowedPicture is allowed elsewhere)")
    }
    elseif ($outputExtensions -contains $extension) {
        $problems.Add("$file - build output or a package")
    }
    elseif ($folders | Where-Object { $outputFolders -contains $_ }) {
        $problems.Add("$file - inside a build or local output folder")
    }
}

foreach ($hit in (Find-TrackedText $userPathPattern)) {
    $parts = Split-Hit $hit
    if ($parts.Value -notmatch $userNamePattern) { continue }

    $name = $Matches['name'].TrimEnd('.', ',', ';', ')', ']', '}').ToLowerInvariant()
    $isVariable = $name.StartsWith('%') -or $name.StartsWith('$') -or $name.StartsWith('{')

    if (-not $isVariable -and $allowedUserNames -notcontains $name) {
        $problems.Add("$($parts.Place) - a path under C:\Users\ with a user name other than the sample names")
    }
}

foreach ($hit in (Find-TrackedText $emailPattern)) {
    $parts = Split-Hit $hit

    # Function@library.dll is how the setup script names a Windows function, not an address.
    if ($parts.Value -match '\.dll$') { continue }

    if (-not (Test-PrivateAddress $parts.Value) -and $parts.Value -notmatch $sampleAddressPattern) {
        $problems.Add("$($parts.Place) - an email address that is not a GitHub private address or a sample")
    }
}

# The project's old GitHub account name, in any tracked file, text or binary, any case.
$oldNameFiles = & git -C $root grep -l -i -F -e $oldAccountName
if ($LASTEXITCODE -gt 1) { throw 'git grep failed.' }
foreach ($file in @($oldNameFiles)) {
    $problems.Add("$file - the project's old GitHub account name")
}

$isShallow = ((& git -C $root rev-parse --is-shallow-repository).Trim() -eq 'true')
$commits = @(& git -C $root log --format='%H%x09%ae%x09%ce' HEAD)
if ($LASTEXITCODE -ne 0) { throw 'git log failed.' }

foreach ($commit in $commits) {
    $fields = $commit.Split("`t")

    if (-not (Test-PrivateAddress $fields[1])) {
        $problems.Add("commit $($fields[0]) - the author's address is not a GitHub private address")
    }

    if (-not (Test-PrivateAddress $fields[2]) -and $fields[2] -ne $gitHubWebCommitter) {
        $problems.Add("commit $($fields[0]) - the committer's address is not a GitHub private address")
    }
}

if ($problems.Count -gt 0) {
    Write-Host 'These must not be committed:'
    $problems | ForEach-Object { Write-Host "  $_" }
    Write-Host 'Remove pictures and build output with git rm --cached and add the folder to .gitignore if needed.'
    Write-Host 'Replace personal data with the sample names, and commit with your GitHub private address (git config user.email).'
    exit 1
}

$scope = "all $($commits.Count) commits"
if ($isShallow) { $scope = "the $($commits.Count) commits in this shallow clone" }
Write-Host "Checked $(@($files).Count) tracked files and $($scope): no pictures, build output or personal data."
