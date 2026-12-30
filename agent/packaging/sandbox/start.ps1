#Requires -Version 5.1
# How worker.ps1 starts a program from its file. worker.ps1 reads this for the functions. For the way "desktop" it also runs
# once inside the package, where Windows hands no variables and no answer on: then it is given a file with the order, and a
# place for its answer.
param([string] $OrderFile = '', [string] $AnswerFile = '') # Names that worker.ps1 doesn't use, as it reads this into itself.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# The same check as in worker.ps1, because this script can also be run by itself.
$account = [Security.Principal.WindowsIdentity]::GetCurrent().Name.Split('\')[-1]
if (@('WDAGUtilityAccount', 'KitUser') -cnotcontains $account -or $PSScriptRoot -cnotlike 'C:\UmbrapenWork\*') {
    Write-Host 'This script is only for Windows Sandbox. Nothing was changed.'
    exit 1
}

# The lines are "start", the way, the program, the package's name, and then the variables.
function Start-FromFile([string[]] $lines) {
    $start = New-Object Diagnostics.ProcessStartInfo $lines[2]
    $start.UseShellExecute = $false # With it, a failure would open a box.
    $start.WorkingDirectory = $env:SystemRoot
    foreach ($line in @($lines | Select-Object -Skip 4)) {
        $name, $value = $line.Split('=', 2)
        $start.EnvironmentVariables[$name] = $value
    }
    [void] [Diagnostics.Process]::Start($start)
}

# One line: Windows' text, and its number at the end.
function Get-ProblemLine([Exception] $problem) {
    # PowerShell wraps what a .NET method throws, and the wrapping has a number of its own that says nothing.
    if ($problem -is [Management.Automation.MethodInvocationException] -and $problem.InnerException) { $problem = $problem.InnerException }
    $number = if ($problem -is [ComponentModel.Win32Exception]) { $problem.NativeErrorCode } else { $problem.HResult }
    $number = if ($problem.Message -match 'HRESULT: 0x([0-9A-F]{8})') { $Matches[1].ToUpperInvariant() } else { '{0:X8}' -f $number }
    "$($problem.Message) 0x$number" -replace '\s+', ' '
}

if ($OrderFile) {
    try { Start-FromFile @([IO.File]::ReadAllLines($OrderFile)); $said = 'ok' }
    catch { $said = Get-ProblemLine $_.Exception }
    [IO.File]::WriteAllText("$AnswerFile.new", $said)
    [IO.File]::Move("$AnswerFile.new", $AnswerFile)
}
