#Requires -Version 5.1
<#
.SYNOPSIS
Installs, starts, crashes and removes the test package inside Windows Sandbox, and writes down what it saw.

.DESCRIPTION
Windows Sandbox starts this by itself. It refuses to run anywhere else. What each line of the results must say stands in
kit.py, on the PC, and not here: this script only looks. One exception: it stops before the installation when the network,
the graphics card or the PC's folder isn't shut off. See README.md in the same folder.
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'parts.ps1')

# Before anything else. On the PC itself it would install and remove things.
if ((Get-Place) -cne 'WDAGUtilityAccount|WDAGUtilityAccount|C:\UmbrapenIn') {
    Write-Host 'This script is only for Windows Sandbox. Nothing was changed.'
    exit 1
}

$in = if (Test-Path variable:kitIn) { $kitIn } else { 'C:\UmbrapenIn' } # Only the tests set the three.
$out = if (Test-Path variable:kitOut) { $kitOut } else { 'C:\UmbrapenOut' }
$work = if (Test-Path variable:kitWork) { $kitWork } else { 'C:\UmbrapenWork' }
$localData = [Environment]::GetFolderPath('LocalApplicationData')
$answers = New-Object System.Collections.Generic.List[string]

# One line of the results. Only plain signs, and not many.
function Add-Answer([string] $name, [object] $value) {
    $text = "$value" -replace '[^A-Za-z0-9.*_-]', '_'
    if ($text.Length -gt 80) { $text = $text.Substring(0, 80) }
    $answers.Add("$name=$text")
    Write-Host "$name=$text"
}

function Show-Step([string] $text) { Write-Host "`n== $text" }

# Which copy of a file a program uses, without its path.
function Get-Origin([string] $path, [string] $folder) {
    if ($path -eq 'none' -or $path -like 'error*') { return 'none' }
    if ($path.StartsWith("$($folder.TrimEnd('\'))\", [StringComparison]::OrdinalIgnoreCase)) { return 'own' }
    return 'other'
}

function Get-Identity([string] $name) {
    if ($name -clike 'UmbrapenTestOnly_*') { return 'package' }
    if ($name -eq 'none') { return 'none' }
    return 'other'
}

# Starts Umbrapen with the hook inside, and gives back what the hook saw, or nothing after this time.
function Start-WithHook([string] $target, [string] $ask, [int] $seconds) {
    foreach ($name in 'hook.txt', 'crash.now') {
        $old = Join-Path $work $name
        if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old }
    }
    [IO.File]::WriteAllText((Join-Path $work 'ask.txt'), $ask)
    Start-AsUser $target
    $report = Join-Path $work 'hook.txt'
    $seen = @{ 'ran' = 'no'; 'privileged' = 'none'; 'identity' = 'error'; 'dump-variable' = 'none'; 'dump-name' = 'none'; 'sodium' = 'none'
        'sodium-file' = 'none'; 'vcruntime-file' = 'none'; 'pairings' = 'none' }
    if (Wait-For { Test-Path -LiteralPath $report } $seconds) {
        foreach ($line in [IO.File]::ReadAllLines($report)) {
            $name, $value = $line.Split('=', 2)
            $seen[$name] = $value
        }
    }
    return $seen
}

# Ends the program in a way that its own crash handler can't catch, as a fault in native code would.
function Invoke-Crash {
    if (@(Find-Program).Count -eq 0) { return 'not-running' }
    [IO.File]::WriteAllText((Join-Path $work 'crash.now'), 'x')
    if (Wait-For { @(Find-Program).Count -eq 0 } 120) { return 'yes' }
    return 'no'
}

function Invoke-Test {
    Show-Step 'The Sandbox itself'
    Add-Answer 'run' ([IO.File]::ReadAllText((Join-Path $in 'run-id.txt')).Trim())
    Add-Answer 'administrator' $(if (Test-Administrator) { 'yes' } else { 'no' })
    $network = if (Test-Network) { 'on' } else { 'off' }
    Add-Answer 'network' $network
    $cards = @(Read-Cards)
    $cards | ForEach-Object { Write-Host "  graphics card: $($_.Name)" }
    $graphics = Get-GraphicsAnswer $cards
    Add-Answer 'graphics' $graphics
    $virtual = [pscustomobject] @{ Name = 'Microsoft Virtual Render Driver'; PNPDeviceID = 'PCI\VEN_1414&DEV_008E\MADE-UP' }
    Add-Answer 'graphics.control' (Get-GraphicsAnswer ($cards + $virtual))
    $folderIs = if (Test-Writable $in) { 'writable' } else { 'read-only' }
    Add-Answer 'in-folder' $folderIs
    [void] (New-Item -ItemType Directory -Path $work)
    Add-Answer 'in-folder.control' $(if (Test-Writable $work) { 'writable' } else { 'read-only' })
    if ("$network $graphics $folderIs" -cne 'off none read-only') {
        throw 'a setting that protects the PC does not work. Nothing was installed. Close the Sandbox'
    }
    $package = Join-Path $in 'Umbrapen-test.msix'
    Add-Answer 'package.sha256' (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLowerInvariant()
    Add-Helpers $in $work

    Show-Step 'What a clean Windows lacks'
    $made = Join-Path $work 'made-up'
    [void] (New-Item -ItemType Directory -Path (Join-Path $made 'dotnet'))
    [IO.File]::WriteAllText((Join-Path $made 'vcruntime140.dll'), 'x')
    $system = Join-Path $env:SystemRoot 'System32'
    Add-Answer 'dotnet' (Find-DotNet @($env:ProgramFiles, ${env:ProgramFiles(x86)}))
    Add-Answer 'dotnet.control' (Find-DotNet @($made))
    Add-Answer 'vcruntime' (Find-VcRuntime @($system, (Join-Path $env:SystemRoot 'SysWOW64'), $env:SystemRoot))
    Add-Answer 'vcruntime.control' (Find-VcRuntime @($made))

    Show-Step 'Before the installation (this looks through the whole drive)'
    $rules = @(Read-Rules)
    Add-Answer 'before.package' @(Find-Package).Count
    Add-Answer 'before.program' @(Find-Program).Count
    Add-Answer 'before.all-rules' $rules.Count
    Add-Answer 'before.rules' @(Select-OwnRules $rules).Count
    Add-Answer 'before.names' @(Find-Names '*umbrapen*').Count
    $dumpsBefore = @(Find-Dumps).Count

    Show-Step 'Installing'
    Add-Answer 'install.unsigned' (Install-Package $package)
    $tools = Join-Path $work 'tools'
    Copy-Item -LiteralPath (Join-Path $in 'tools') -Destination $tools -Recurse
    $signed = Join-Path $work 'signed.msix'
    Copy-Item -LiteralPath $package -Destination $signed
    $signer = New-Signer
    Add-Signature (Join-Path $tools 'signtool.exe') $signed $signer
    Add-Answer 'install.untrusted' (Install-Package $signed)
    Add-Trust $signer $work
    Add-Answer 'install.trusted' (Install-Package $signed)
    $installed = @(Find-Package)
    Add-Answer 'installed.package' $installed.Count
    if ($installed.Count -ne 1) { throw 'the package is not there' }
    $folder = $installed[0].InstallLocation
    $data = Join-Path $localData "Packages\$($installed[0].PackageFamilyName)"
    $app = "shell:AppsFolder\$($installed[0].PackageFamilyName)!App"

    Show-Step 'The firewall rule'
    $own = @(Select-OwnRules @(Read-Rules))
    Add-Answer 'rules' $own.Count
    if ($own.Count -ge 1) {
        $found = Get-RuleAnswers $own[0] $folder
        foreach ($name in $found.Keys) { Add-Answer $name $found[$name] }
    }

    Show-Step 'Does anything start by itself? (30 seconds)'
    Add-Answer 'idle.program' $(if (Wait-For { @(Find-Program).Count -gt 0 } 30) { 'started' } else { 'none' })
    Add-Answer 'idle.all-tasks' @(Read-Tasks).Count
    Add-Answer 'idle.all-services' @(Read-Services).Count
    Add-Answer 'idle.autostart' @(Find-Autostart).Count
    Add-MadeUpAutostart
    Add-Answer 'idle.autostart.control' @(Find-Autostart).Count
    Remove-MadeUpAutostart

    Show-Step 'The first start. Umbrapen should open its window'
    Start-AsUser $app
    [void] (Wait-For { @(Find-Program | Where-Object { (Get-Window $_.Id) -ne 'none' }).Count -gt 0 } 90)
    $running = @(Find-Program)
    Add-Answer 'start.program' $running.Count
    $same = $false
    if ($running.Count -ge 1) {
        Add-Answer 'start.kind' (Get-StartKind (Get-CommandLine $running[0].Id))
        Start-Sleep -Seconds 5 # A program that fails just after its window counts as failed.
        $same = "$(Find-Program | ForEach-Object { $_.Id })" -eq "$($running[0].Id)"
        Add-Answer 'start.same' $(if ($same) { 'yes' } else { 'no' })
    }
    if ($same) {
        Add-Answer 'start.window' (Get-Window $running[0].Id)
        Add-Answer 'start.window.control' (Get-Window $PID)
        Add-Answer 'start.identity' (Get-Identity (Get-PackageOf $running[0].Id))
        Add-Answer 'start.identity.control' (Get-Identity (Get-PackageOf $PID))
        Add-Answer 'start.dotnet' (Get-Origin (Get-ModulePath $running[0] 'coreclr.dll') $folder)
    }
    Stop-Program

    Show-Step 'The second start, with a look from inside. It pairs a made-up iPad and then crashes'
    $dumps = Join-Path $work 'dumps'
    [void] (New-Item -ItemType Directory -Path $dumps)
    $dumpName = Join-Path $dumps '%p.dmp'
    Set-KitVariables @{ 'DOTNET_STARTUP_HOOKS' = (Join-Path $work 'hook.dll'); 'UMBRAPEN_KIT' = $work
        'DOTNET_DbgEnableMiniDump' = '1'; 'DOTNET_DbgMiniDumpName' = $dumpName }
    $seen = Start-WithHook $app 'pair' 90
    Add-Answer 'inside.ran' $seen['ran']
    Add-Answer 'inside.administrator' $seen['privileged']
    Add-Answer 'inside.identity' (Get-Identity $seen['identity'])
    Add-Answer 'inside.sodium' $seen['sodium']
    Add-Answer 'inside.sodium-file' (Get-Origin $seen['sodium-file'] $folder)
    Add-Answer 'inside.vcruntime-file' (Get-Origin $seen['vcruntime-file'] $folder)
    Add-Answer 'inside.pairings' $seen['pairings']
    Add-Answer 'crash.variable' $seen['dump-variable']
    Add-Answer 'crash.place' $(if ($seen['dump-name'] -eq $dumpName) { 'right' } else { 'other' })
    Add-Answer 'crash.ended' (Invoke-Crash)
    Start-Sleep -Seconds 10 # Windows' own report may still be written.
    Add-Answer 'crash.dumps' (@(Get-ChildItem -LiteralPath $dumps).Count + @(Find-Dumps).Count - $dumpsBefore)

    Show-Step 'The third start. The made-up iPad should still be there'
    $seen = Start-WithHook $app 'count' 90
    Add-Answer 'again.pairings' $seen['pairings']

    Show-Step 'Removing it while it runs'
    Add-Answer 'present.program' @(Find-Program).Count
    Add-Answer 'present.folder' $(if (Test-Path -LiteralPath $folder) { 'yes' } else { 'no' })
    Add-Answer 'present.package-data' $(if (Test-Path -LiteralPath $data) { 'yes' } else { 'no' })
    Add-Answer 'present.pairings' $(if (@(Find-Names 'devices.dat').Count -gt 0) { 'yes' } else { 'no' })
    # agent/src/Platform/OwnFolder.cs. Read while the package is there: afterwards nobody can tell where the list was.
    Add-Answer 'present.pairings-place' $(if (Test-Path -LiteralPath (Join-Path $data 'LocalCache\Umbrapen\devices.dat')) { 'own' } else { 'other' })
    Add-Answer 'present.plain-data' $(if (Test-Path -LiteralPath (Join-Path $localData 'Umbrapen')) { 'yes' } else { 'no' })
    Add-Answer 'present.names' @(Find-Names '*umbrapen*').Count
    Add-Answer 'present.autostart' @(Find-Autostart).Count # What Umbrapen set itself could go away with it.
    Add-Answer 'uninstall' (Uninstall-Package $installed[0].PackageFullName)
    [void] (Wait-For { @(Find-Program).Count -eq 0 -and -not (Test-Path -LiteralPath $folder) } 60)
    Add-Answer 'left.package' @(Find-Package).Count
    Add-Answer 'left.program' @(Find-Program).Count
    Add-Answer 'left.rules' @(Select-OwnRules @(Read-Rules)).Count
    Add-Answer 'left.folder' $(if (Test-Path -LiteralPath $folder) { 'yes' } else { 'no' })
    Add-Answer 'left.package-data' $(if (Test-Path -LiteralPath $data) { 'yes' } else { 'no' })
    Add-Answer 'left.plain-data' $(if (Test-Path -LiteralPath (Join-Path $localData 'Umbrapen')) { 'yes' } else { 'no' })
    Add-Answer 'left.pairings' $(if (@(Find-Names 'devices.dat').Count -gt 0) { 'yes' } else { 'no' })
    Add-Answer 'left.autostart' @(Find-Autostart).Count
    $names = @(Find-Names '*umbrapen*')
    Add-Answer 'left.names' $names.Count
    $names | Select-Object -First 30 | ForEach-Object { Write-Host "  still there: $_" }

    Show-Step 'The control: the same files without a package, plus the file that writes dumps'
    Stop-Program
    $copy = Join-Path $work 'copy'
    Expand-Package $package $copy
    Copy-Item -LiteralPath (Join-Path $in 'createdump.exe') -Destination $copy
    $program = Join-Path $copy 'Umbrapen.exe'
    $seen = Start-WithHook $program 'nothing' 90
    Add-Answer 'control.ran' $seen['ran']
    Add-Answer 'control.identity' (Get-Identity $seen['identity'])
    Add-Answer 'control.sodium' $seen['sodium']
    Add-Answer 'control.crash.ended' (Invoke-Crash)
    [void] (Wait-For { @(Get-ChildItem -LiteralPath $dumps -Filter '*.dmp').Count -gt 0 } 30)
    Add-Answer 'control.dumps' @(Get-ChildItem -LiteralPath $dumps -Filter '*.dmp').Count
    Add-Answer 'control.plain-data' $(if (Test-Path -LiteralPath (Join-Path $localData 'Umbrapen')) { 'yes' } else { 'no' })
    Stop-Program

    Show-Step 'The control: the copy without the file from Visual C++'
    Remove-Item -LiteralPath (Join-Path $copy 'vcruntime140.dll')
    $seen = Start-WithHook $program 'nothing' 90
    Add-Answer 'control.no-vcruntime.ran' $seen['ran']
    Add-Answer 'control.no-vcruntime.sodium' $(if ($seen['sodium'] -eq 'loaded') { 'loaded' } else { 'failed' })
    Stop-Program

    Show-Step 'The copy without a main file of its .NET. Windows may show an error'
    Remove-Item -LiteralPath (Join-Path $copy 'coreclr.dll')
    $seen = Start-WithHook $program 'nothing' 30
    Add-Answer 'control.no-dotnet.ran' $seen['ran']
    Stop-Program
    Add-Answer 'end' 'complete'
}

$code = 1
try {
    Invoke-Test
    $code = 0
}
catch {
    # Without its last line the PC takes the result for a failure. The reason is only shown here.
    Write-Host "The test stopped: $($_.Exception.Message)"
    Write-Host $_.ScriptStackTrace
}
finally {
    $file = Join-Path $out 'results.txt'
    [IO.File]::WriteAllLines("$file.new", $answers, [Text.Encoding]::ASCII)
    [IO.File]::Move("$file.new", $file)
}
Write-Host "`nFinished. The results are written. You can close the Sandbox now."
exit $code
