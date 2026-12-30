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
if (-not (Test-Sandbox)) {
    Write-Host 'This script is only for Windows Sandbox. Nothing was changed.'
    exit 1
}

$in = if (Test-Path variable:kitIn) { $kitIn } else { 'C:\UmbrapenIn' } # Only the tests set the three.
$out = if (Test-Path variable:kitOut) { $kitOut } else { 'C:\UmbrapenOut' }
$work = if (Test-Path variable:kitWork) { $kitWork } else { 'C:\UmbrapenWork' }
$answers = New-Object System.Collections.Generic.List[string]
$leftNames = New-Object System.Collections.Generic.List[string]
$steps = 15 # So many steps does Invoke-Test show.
$step = 0
$stepText = ''

# One line of the results. Only plain signs, and not many.
function Add-Answer([string] $name, [object] $value) {
    $text = "$value" -replace '[^A-Za-z0-9.*_-]', '_'
    if ($text.Length -gt 80) { $text = $text.Substring(0, 80) }
    $answers.Add("$name=$text")
    Write-Host "$name=$text"
}

# The whole file under another name first, and then in its place, so that a half one never counts.
function Write-Results([string[]] $more) {
    $file = Join-Path $out 'results.txt'
    [IO.File]::WriteAllLines("$file.new", [string[]] (@($answers) + $more), [Text.Encoding]::ASCII)
    if (Test-Path -LiteralPath $file) { [IO.File]::Delete($file) }
    [IO.File]::Move("$file.new", $file)
}

# What is known so far, in case the Sandbox is closed or hangs. It says so itself, and the next one takes its place.
function Save-Results {
    try { Write-Results "stopped.step=$step", 'stopped.why=cut-off', 'stopped.number=00000000' }
    catch { Write-Host "  not written yet: $($_.Exception.Message)" }
}

function Show-Step([string] $text) {
    $script:step++
    $script:stepText = $text
    Write-Host "`n== $(Get-Date -Format 'HH:mm') Step $step of $steps`: $text"
    Save-Results
}

# The lines that need the installed program to start, and those that also need variables to reach it.
$needVariables = 'inside.ran', 'inside.administrator', 'inside.identity', 'inside.sodium', 'inside.sodium-file',
'inside.vcruntime-file', 'inside.pairings', 'crash.variable', 'crash.place', 'crash.ended', 'crash.dumps',
'crash.windows-dumps', 'again.pairings'
$needPairings = 'present.pairings', 'present.pairings-place'
$needStart = 'start.program', 'start.kind', 'start.same', 'start.window', 'start.window.control', 'start.administrator',
'start.administrator.control', 'start.user', 'start.user.control', 'start.identity','start.identity.control', 'start.dotnet'

function Skip-Answers([string[]] $names) {
    foreach ($name in $names) { Add-Answer $name 'not-tested' }
}

# A start that fails or hangs makes its own lines fail, and the rest is still tested.
function Start-OrTell([hashtable] $worker, [string] $program) {
    try { Start-AsUser $worker $program; return $true }
    catch { Write-Host "  not started: $($_.Exception.Message)"; return $false }
}

# Whether a running program belongs to this user. "unknown" when Windows doesn't say.
function Get-Owner([int] $process, [string] $sid) {
    try { if ((Get-ProgramUser $process) -ceq $sid) { 'own' } else { 'other' } }
    catch { Write-Host "  whose program: $($_.Exception.Message)"; 'unknown' }
}

# Starts the installed program as this worker and in this way, and says in a fixed word what came of it. The program itself
# is asked for its rights and its package. Umbrapen decides by itself whether it runs, and nothing here changes that.
function Test-Start([hashtable] $worker, [string] $kind) {
    $worker.start = $kind
    Stop-Program # One from an earlier way that hung could come late.
    try {
        try { Start-AsUser $worker $worker.app }
        catch {
            Write-Host "  $($worker.way)-$kind`: $($_.Exception.Message)"
            $why, $number = Get-StopAnswers $_.Exception
            return $(switch ($why) { 'order-timeout' { 'no-answer' } 'no-worker' { 'no-worker' } default { "refused-$number" } })
        }
        [void] (Wait-For { @(Find-Program | Where-Object { (Get-Window $_.Id) -ne 'none' }).Count -gt 0 } 60)
        $running = @(Find-Program)
        if ($running.Count -ne 1) { return 'no-program' }
        $process = $running[0].Id
        if (Test-ProgramElevated $process) { return 'administrator' }
        $owner = Get-Owner $process $worker.sid
        if ($owner -ne 'own') { return $(if ($owner -eq 'other') { 'other-user' } else { 'unknown-user' }) }
        $window = Get-Window $process
        if ($window -ne 'shown') { return $(if ($window -eq 'box') { 'box' } else { 'no-window' }) }
        if ((Get-Identity (Get-PackageOf $process)) -ne 'package') { return 'no-identity' }
        return 'works'
    }
    catch {
        Write-Host "  $($worker.way)-$kind`: $($_.Exception.Message)" # Such as a program that ended while it was looked at.
        return 'no-program'
    }
    finally { Stop-Program }
}

# A worker that isn't an administrator, or nothing. A way that fails is only shown, and the next one is tried.
function Find-Worker([string[]] $ways) {
    foreach ($way in $ways) {
        try {
            $worker = New-Worker $way $in (Join-Path $work $way)
            $elevated, $worker.sid, $worker.localData, $worker.startup, $worker.process = Send-Order $worker @('who') 90
            if ($elevated -ceq 'no') { return $worker }
            Write-Host "  the way '$way' gives administrator rights"
            [void] (Send-Order $worker @('end') 30)
        }
        catch { Write-Host "  the way '$way' does not work: $($_.Exception.Message)" }
    }
}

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
function Start-WithHook([hashtable] $worker, [string] $program, [string] $ask, [int] $seconds) {
    foreach ($name in 'hook.txt', 'crash.now') {
        $old = Join-Path $work $name
        if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old }
    }
    [IO.File]::WriteAllText((Join-Path $work 'ask.txt'), $ask)
    $isStarted = Start-OrTell $worker $program
    $report = Join-Path $work 'hook.txt'
    $seen = @{ 'ran' = 'no'; 'privileged' = 'none'; 'identity' = 'error'; 'dump-variable' = 'none'; 'dump-name' = 'none'; 'sodium' = 'none'
        'sodium-file' = 'none'; 'vcruntime-file' = 'none'; 'pairings' = 'none' }
    if ($isStarted -and (Wait-For { Test-Path -LiteralPath $report } $seconds)) {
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
    $adapters = @(Read-Adapters)
    $network = Get-NetworkAnswer (Test-Network) $adapters
    if ($network -ceq 'off') {
        Start-Sleep -Seconds 15 # Right after its start, Windows may still be setting one up.
        $adapters = @(Read-Adapters)
        $network = Get-NetworkAnswer (Test-Network) $adapters
    }
    $adapters | ForEach-Object { Write-Host "  network adapter: $($_.Description), $($_.OperationalStatus)" }
    Add-Answer 'network' $network
    $madeUp = [pscustomobject] @{ Description = 'made up'; OperationalStatus = 'Up' }
    Add-Answer 'network.control' (Get-NetworkAnswer $false ($adapters + $madeUp))
    Add-Answer 'network.adapters' $adapters.Count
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
        throw (New-Stop 'protection' 'a setting that protects the PC does not work. Nothing was installed')
    }
    $package = Join-Path $in 'Umbrapen-test.msix'
    Add-Answer 'package.sha256' (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLowerInvariant()
    Add-Helpers $in $work

    Show-Step 'A way to start programs without administrator rights'
    Enable-Inspection
    Add-UsersRights $work
    Add-Answer 'uac' (Get-Uac)
    $worker = Find-Worker 'limited', 'other-user'
    Add-Answer 'user.way' $(if ($worker) { $worker.way } else { 'none' })
    if (-not $worker) {
        throw (New-Stop 'no-way' 'no way to start a program without administrator rights works here, and Umbrapen refuses to run with them. Nothing was installed')
    }
    Add-Answer 'user.administrator' 'no' # Find-Worker gives back no other.
    Add-Answer 'user.administrator.control' $(if (Test-Elevated) { 'yes' } else { 'no' })
    $pen = try { Send-Order $worker @('pen') 60 } catch { Write-Host "  $($_.Exception.Message)"; 'error' }
    Add-Answer 'pen' $pen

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
    Add-Answer 'before.package' @(Find-Package $worker.sid).Count
    Add-Answer 'before.program' @(Find-Program).Count
    Add-Answer 'before.all-rules' $rules.Count
    Add-Answer 'before.rules' @(Select-OwnRules $rules).Count
    Add-Answer 'before.names' @(Find-Names '*umbrapen*').Count
    $dumpsBefore = @(Find-Dumps).Count

    Show-Step 'Installing'
    $unsigned = Join-Path $work 'unsigned.msix' # The other user may not see the PC's folder.
    Copy-Item -LiteralPath $package -Destination $unsigned
    Add-Answer 'install.unsigned' (Install-Package $worker $unsigned)
    $tools = Join-Path $work 'tools'
    Copy-Item -LiteralPath (Join-Path $in 'tools') -Destination $tools -Recurse
    $signed = Join-Path $work 'signed.msix'
    Copy-Item -LiteralPath $package -Destination $signed
    $signer = New-Signer
    Add-Signature (Join-Path $tools 'signtool.exe') $signed $signer
    Add-Answer 'install.untrusted' (Install-Package $worker $signed)
    Add-Trust $signer $work
    Add-Answer 'install.trusted' (Install-Package $worker $signed)
    $installed = @(Find-Package $worker.sid)
    Add-Answer 'installed.package' $installed.Count
    if ($installed.Count -ne 1) { throw (New-Stop 'package-missing' 'the package is not there') }
    $folder = $installed[0].InstallLocation
    $app = Join-Path $folder 'Umbrapen.exe'
    Add-Answer 'installed.rules' @(Select-OwnRules @(Read-Rules)).Count # Before a second user installs it too.

    Show-Step 'Ways to start it as an ordinary user. Umbrapen should open its window at least once'
    $first = $worker
    $found = 'none'
    $removed = 'not-needed' # For the user, if any, whose installation isn't used from here on.
    $results = New-Object System.Collections.Generic.List[string]
    foreach ($user in 'limited', 'other-user') {
        $trying = $null
        if ($found -ceq 'none') {
            if ($user -ceq $first.way) { $trying = $first }
            elseif ($first.way -ceq 'limited') {
                # The installation is each user's own, so the second one needs it too.
                $trying = Find-Worker $user
                if ($trying -and (Install-Package $trying $signed) -cne 'done') { $trying = $null }
            }
        }
        if ($trying) { $trying.app = $app; $trying.family = $installed[0].PackageFamilyName }
        foreach ($kind in 'file', 'desktop', 'activated') {
            if ($trying -and $found -ceq 'none') {
                $result = Test-Start $trying $kind
                if ($result -ceq 'works') { $found = "$user-$kind"; $worker = $trying }
                else {
                    try { Clear-PlainData $trying } catch { Write-Host "  the plain folder stays: $($_.Exception.Message)" }
                }
            }
            else { $result = if ($found -cne 'none') { 'not-tried' } else { 'not-installed' } }
            $results.Add($result)
            Add-Answer "start.way.$($results.Count)" $result
            Save-Results
        }
        if ($trying -and $trying -ne $first -and $found -ceq 'none') { $removed = Uninstall-Package $trying $installed[0].PackageFullName }
    }
    if ($worker -ne $first) { $removed = Uninstall-Package $first $installed[0].PackageFullName }
    Add-Answer 'start.removed' $removed
    Add-Answer 'start.way' $found
    $canStart = $found -cne 'none'
    $canTell = $canStart -and $worker.start -cne 'activated' # Whether variables reach the program.
    $localData = $worker.localData
    $data = Join-Path $localData "Packages\$($installed[0].PackageFamilyName)"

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
    Add-Answer 'idle.autostart' @(Find-Autostart $worker).Count
    Add-MadeUpAutostart $worker.sid
    # If Windows refuses that one, the control counts 1 and fails, and the test goes on.
    try { Add-MadeUpStartTask $worker.sid } catch { Write-Host "  no made-up start task: $($_.Exception.Message)" }
    Add-Answer 'idle.autostart.control' @(Find-Autostart $worker).Count
    Remove-MadeUpAutostart $worker.sid
    try { Remove-MadeUpStartTask $worker.sid } catch { Write-Host "  the made-up start task stays: $($_.Exception.Message)" }

    Show-Step 'The first start. Umbrapen should open its window'
    if (-not $canStart) { Skip-Answers $needStart }
    else {
        if (Start-OrTell $worker $app) {
            [void] (Wait-For { @(Find-Program | Where-Object { (Get-Window $_.Id) -ne 'none' }).Count -gt 0 } 90)
        }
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
            Add-Answer 'start.administrator' $(if (Test-ProgramElevated $running[0].Id) { 'yes' } else { 'no' })
            Add-Answer 'start.administrator.control' $(if (Test-ProgramElevated $PID) { 'yes' } else { 'no' })
            Add-Answer 'start.user' (Get-Owner $running[0].Id $worker.sid)
            Add-Answer 'start.user.control' (Get-Owner $PID 'S-1-5-18') # This script isn't Windows' own.
            Add-Answer 'start.identity' (Get-Identity (Get-PackageOf $running[0].Id))
            Add-Answer 'start.identity.control' (Get-Identity (Get-PackageOf $PID))
            Add-Answer 'start.dotnet' (Get-Origin (Get-ModulePath $running[0] 'coreclr.dll') $folder)
        }
        Stop-Program
    }

    Show-Step 'The second start, with a look from inside. It pairs a made-up iPad and then crashes'
    $dumps = Join-Path $work 'dumps'
    [void] (New-Item -ItemType Directory -Path $dumps)
    $dumpName = Join-Path $dumps '%p.dmp'
    $worker.variables = @{ 'DOTNET_STARTUP_HOOKS' = (Join-Path $work 'hook.dll'); 'UMBRAPEN_KIT' = $work
        'DOTNET_DbgEnableMiniDump' = '1'; 'DOTNET_DbgMiniDumpName' = $dumpName }
    if (-not $canTell) { Skip-Answers ($needVariables -ne 'again.pairings') }
    else {
        $seen = Start-WithHook $worker $app 'pair' 90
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
        Stop-Program # In case it didn't end.
        Add-Answer 'crash.dumps' @(Get-ChildItem -LiteralPath $dumps).Count
        Add-Answer 'crash.windows-dumps' ([Math]::Max(0, @(Find-Dumps).Count - $dumpsBefore))
    }

    Show-Step 'The third start. The made-up iPad should still be there'
    if ($canTell) {
        $seen = Start-WithHook $worker $app 'count' 90
        Add-Answer 'again.pairings' $seen['pairings']
    }
    else {
        Skip-Answers 'again.pairings'
        if ($canStart) {
            # So that it is removed while it runs all the same.
            if (Start-OrTell $worker $app) { [void] (Wait-For { @(Find-Program).Count -gt 0 } 90) }
        }
    }

    Show-Step 'Removing it while it runs'
    if ($canStart) { Add-Answer 'present.program' @(Find-Program).Count } else { Skip-Answers 'present.program' }
    Add-Answer 'present.folder' $(if (Test-Path -LiteralPath $folder) { 'yes' } else { 'no' })
    Add-Answer 'present.package-data' $(if (Test-Path -LiteralPath $data) { 'yes' } else { 'no' })
    if (-not $canTell) { Skip-Answers $needPairings } # Nothing could make a list.
    else {
        Add-Answer 'present.pairings' $(if (@(Find-Names 'devices.dat').Count -gt 0) { 'yes' } else { 'no' })
        # agent/src/Platform/OwnFolder.cs. Read while the package is there: afterwards nobody can tell where the list was.
        Add-Answer 'present.pairings-place' $(if (Test-Path -LiteralPath (Join-Path $data 'LocalCache\Umbrapen\devices.dat')) { 'own' } else { 'other' })
    }
    Add-Answer 'present.plain-data' $(if (Test-Path -LiteralPath (Join-Path $localData 'Umbrapen')) { 'yes' } else { 'no' })
    Add-Answer 'present.names' @(Find-Names '*umbrapen*').Count
    Add-Answer 'present.autostart' @(Find-Autostart $worker).Count # What Umbrapen set itself could go away with it.
    Add-Answer 'uninstall' (Uninstall-Package $worker $installed[0].PackageFullName)
    [void] (Wait-For { @(Find-Program).Count -eq 0 -and -not (Test-Path -LiteralPath $folder) } 60)
    Add-Answer 'left.package' @(Find-Package $worker.sid).Count
    Add-Answer 'left.program' @(Find-Program).Count
    Add-Answer 'left.rules' @(Select-OwnRules @(Read-Rules)).Count
    Add-Answer 'left.folder' $(if (Test-Path -LiteralPath $folder) { 'yes' } else { 'no' })
    Add-Answer 'left.package-data' $(if (Test-Path -LiteralPath $data) { 'yes' } else { 'no' })
    Add-Answer 'left.plain-data' $(if (Test-Path -LiteralPath (Join-Path $localData 'Umbrapen')) { 'yes' } else { 'no' })
    Add-Answer 'left.pairings' $(if (@(Find-Names 'devices.dat').Count -gt 0) { 'yes' } else { 'no' })
    Add-Answer 'left.autostart' @(Find-Autostart $worker).Count
    $names = @(Find-Names '*umbrapen*')
    Add-Answer 'left.names' $names.Count
    Add-Answer 'left.names.windows' @(Select-WindowsNotes $names).Count
    Add-Answer 'left.names.kit' @(Find-Names '*umbrapen*' -ofTheKit).Count
    $names | Select-Object -First 30 | ForEach-Object { $leftNames.Add($_) } # Shown at the very end, where nothing pushes them away.

    Show-Step 'The control: the same files without a package, plus the file that writes dumps'
    Stop-Program
    $copy = Join-Path $work 'copy'
    Expand-Package $package $copy
    Copy-Item -LiteralPath (Join-Path $in 'createdump.exe') -Destination $copy
    $program = Join-Path $copy 'Umbrapen.exe'
    # 'count' waits until Umbrapen has opened its list, for which it makes its folder. With 'nothing' the crash can come before that.
    $seen = Start-WithHook $worker $program 'count' 90
    Add-Answer 'control.ran' $seen['ran']
    Add-Answer 'control.identity' (Get-Identity $seen['identity'])
    Add-Answer 'control.sodium' $seen['sodium']
    $already = @(Get-ChildItem -LiteralPath $dumps -Filter '*.dmp').Count # A late one of the package's crash is no control.
    Add-Answer 'control.dumps.before' $already
    Add-Answer 'control.crash.ended' (Invoke-Crash)
    [void] (Wait-For { @(Get-ChildItem -LiteralPath $dumps -Filter '*.dmp').Count -gt $already } 30)
    Add-Answer 'control.dumps' (@(Get-ChildItem -LiteralPath $dumps -Filter '*.dmp').Count - $already)
    Add-Answer 'control.plain-data' $(if (Test-Path -LiteralPath (Join-Path $localData 'Umbrapen')) { 'yes' } else { 'no' })
    Stop-Program

    Show-Step 'The control: the copy without the file from Visual C++'
    Remove-Item -LiteralPath (Join-Path $copy 'vcruntime140.dll')
    $seen = Start-WithHook $worker $program 'nothing' 90
    Add-Answer 'control.no-vcruntime.ran' $seen['ran']
    Add-Answer 'control.no-vcruntime.sodium' $(if ($seen['sodium'] -eq 'loaded') { 'loaded' } else { 'failed' })
    Stop-Program

    Show-Step 'The copy without a main file of its .NET. Windows may show an error'
    Remove-Item -LiteralPath (Join-Path $copy 'coreclr.dll')
    $seen = Start-WithHook $worker $program 'nothing' 30
    Add-Answer 'control.no-dotnet.ran' $seen['ran']
    Stop-Program
    Add-Answer 'end' 'complete'
}

$reason = ''
$code = 1
Write-Host "This takes about 16 minutes and has $steps steps. Some take a few minutes without a new line, and step 6 alone up to 35 minutes if Windows doesn't answer. Please don't click anything."
try {
    Invoke-Test
    $code = 0
}
catch {
    # Without its last line the PC takes the result for a failure. The results get the step, a word from a fixed list and a
    # number. The reason's text can hold anything, so it is only shown here.
    $reason = $_.Exception.Message
    Write-Host "`nIt stopped: $reason" # Here too, in case the results can't be written.
    Write-Host "`n$($_.ScriptStackTrace)"
    $why, $number = Get-StopAnswers $_.Exception
    Add-Answer 'stopped.step' $step
    Add-Answer 'stopped.why' $why
    Add-Answer 'stopped.number' $number
}
finally { Write-Results @() }
if ($leftNames.Count -gt 0) {
    Write-Host "`nFiles or folders with Umbrapen in their name that were left. Please note them:"
    $leftNames | ForEach-Object { Write-Host "  still there: $_" }
}
if ($code -eq 0) { Write-Host "`nFinished. The results are written. You can close the Sandbox now." }
else {
    Write-Host "`nTHE TEST STOPPED EARLY, at step $step of $steps ($stepText)."
    Write-Host "The reason: $reason"
    Write-Host 'Please take a photo of this window before you close the Sandbox. The results hold only the number of the reason, not its text.'
}
exit $code
