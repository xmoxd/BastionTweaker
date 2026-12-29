<#
.SYNOPSIS
    Reads the crash dumps Windows kept of Bastion during an end-to-end run. Runs inside the
    test machine, after the run, never on a computer you use.

.DESCRIPTION
    Initialize-E2EGuest.ps1 asks Windows Error Reporting to keep a full dump whenever
    BastionTweaker.exe crashes. For each dump this runs the console debugger (cdb.exe, copied in
    from the host's Windows Kits by Invoke-E2E.ps1) with !analyze -v, which also shows an
    exception WinUI stored before ending the app (0xc000027b), and writes everything to
    results\dumps.txt, which comes back with the results. Symbols come from Microsoft's
    public symbol server into the test machine's own cache.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Root,
    [Parameter(Mandatory = $true)][string]$Debuggers
)

$ErrorActionPreference = 'Stop'
$dumpFolder = Join-Path $Root 'dumps'
$report = Join-Path $Root 'results\dumps.txt'
$cdb = Join-Path $Debuggers 'cdb.exe'
$symbols = 'srv*{0}*https://msdl.microsoft.com/download/symbols' -f (Join-Path $Root 'symbols')
$limitSeconds = 900
$commands = '.symopt+ 0x40; !analyze -v; .echo ---- stored exception context; .ecxr; kc 60; .echo ---- modules; lm; q'

$dumps = @(Get-ChildItem -LiteralPath $dumpFolder -Filter '*.dmp' -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTimeUtc)
$lines = [System.Collections.Generic.List[string]]::new()
$lines.Add("$($dumps.Count) crash dumps of BastionTweaker.exe")
foreach ($dump in $dumps) {
    $lines.Add('')
    $lines.Add(('==== {0}  {1:u}  {2:n0} MB' -f $dump.Name, $dump.LastWriteTimeUtc, ($dump.Length / 1MB)))
    $output = Join-Path $Root ("dumps\{0}.txt" -f $dump.BaseName)
    $process = Start-Process -FilePath $cdb -ArgumentList @('-z', "`"$($dump.FullName)`"", '-y', "`"$symbols`"", '-c', "`"$commands`"", '-logo', "`"$output`"") -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit($limitSeconds * 1000)) {
        $process.Kill()
        $lines.Add("cdb did not finish within $($limitSeconds / 60) minutes; what it wrote so far follows.")
    }
    if (Test-Path -LiteralPath $output) { foreach ($line in [IO.File]::ReadAllLines($output)) { $lines.Add($line) } }
}
[IO.File]::WriteAllLines($report, $lines)
Write-Output "Read $($dumps.Count) crash dumps into results\dumps.txt."
