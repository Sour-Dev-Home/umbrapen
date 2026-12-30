#Requires -Version 5.1
# Runs in the Sandbox as an ordinary user, for as long as the test does. inside.ps1 starts it and leaves it one file per
# order. What it starts has its rights, its desktop and its user. So before anything is installed, inside.ps1 asks it whether
# it is an administrator, and that is the answer for Umbrapen too.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$account = [Security.Principal.WindowsIdentity]::GetCurrent().Name.Split('\')[-1]
if (@('WDAGUtilityAccount', 'KitUser') -cnotcontains $account -or $PSScriptRoot -cnotlike 'C:\UmbrapenWork\*') {
    Write-Host 'This script is only for Windows Sandbox. Nothing was changed.'
    exit 1
}
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Start.cs')))

. (Join-Path $PSScriptRoot 'start.ps1')

# Windows' command hands neither variables nor an answer on. So start.ps1 runs inside the package, reads this same order,
# starts the program and writes down what came of it.
function Start-FromInside([string] $family) {
    $said = Join-Path $PSScriptRoot "inside-$turn.txt"
    Invoke-CommandInDesktopPackage -PackageFamilyName $family -AppId 'App' -PreventBreakaway `
        -Command "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" `
        -Args ("-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'start.ps1')`"" +
        " -OrderFile `"$file`" -AnswerFile `"$said`"")
    for ($tries = 0; $tries -lt 200 -and -not (Test-Path -LiteralPath $said); $tries++) { Start-Sleep -Milliseconds 200 }
    if (-not (Test-Path -LiteralPath $said)) {
        # Nothing of it stays open.
        Get-CimInstance Win32_Process -Filter "Name = 'powershell.exe'" | Where-Object { "$($_.CommandLine)".Contains($said) } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        throw (New-Object TimeoutException 'no answer from inside the package')
    }
    $text = [IO.File]::ReadAllText($said)
    if ($text -cne 'ok') { throw ($text -replace ' 0x([0-9A-F]{8})$', ' (HRESULT: 0x$1)') }
}

# Only these six. It never runs a text that it is given.
function Invoke-Order([string[]] $order) {
    switch -CaseSensitive ($order[0]) {
        'who' {
            $(if ([UmbrapenStart]::IsElevated()) { 'yes' } else { 'no' })
            [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
            foreach ($name in 'LocalApplicationData', 'Startup') { [Environment]::GetFolderPath($name, 'DoNotVerify') }
            $PID
        }
        'pen' { [UmbrapenStart]::TryDevice(3) }
        'install' { Add-AppxPackage -Path $order[1] }
        'remove' { Remove-AppxPackage -Package $order[1] }
        'start' {
            switch -CaseSensitive ($order[1]) {
                # Straight from its file. Windows gives an installed one the package's identity then too
                # (docs/raw-sources/ms-windows-sandbox-first-run.md).
                'file' { Start-FromFile $order }
                'desktop' { Start-FromInside $order[3] }
                # As the Start menu does. Variables don't reach the program.
                'activated' { [UmbrapenStart]::Activate("$($order[3])!App") }
                default { throw 'a way to start that it does not know' }
            }
        }
        'end' { }
        default { throw 'an order that it does not know' }
    }
}

for ($turn = 1; ; $turn++) {
    $file = Join-Path $PSScriptRoot "order-$turn.txt"
    while (-not (Test-Path -LiteralPath $file)) { Start-Sleep -Milliseconds 200 }
    $order = @([IO.File]::ReadAllLines($file))
    try { $answer = @('ok') + @(Invoke-Order $order) }
    catch {
        $answer = 'error', (Get-ProblemLine $_.Exception)
    }
    # Moved into place, so that nobody reads half of it.
    $report = Join-Path $PSScriptRoot "answer-$turn.txt"
    [IO.File]::WriteAllLines("$report.new", [string[]] $answer)
    [IO.File]::Move("$report.new", $report)
    if ($order[0] -ceq 'end') { break }
}
