# What inside.ps1 asks Windows and has it do. Functions only: reading this file does nothing.
# Those that start, end, install, remove or make something begin with Assert-Sandbox, whoever calls them.

# Windows' own answer for the account too, because anybody can set the variable.
function Get-Place {
    $account = [Security.Principal.WindowsIdentity]::GetCurrent().Name.Split('\')[-1]
    "$env:USERNAME|$account|$PSScriptRoot"
}

function Test-Sandbox { (Get-Place) -ceq 'WDAGUtilityAccount|WDAGUtilityAccount|C:\UmbrapenIn' }

# Not only at the start of inside.ps1: on 2026-12-30 a test called Stop-Program by itself on the PC, where the real Umbrapen may run.
function Assert-Sandbox { if (-not (Test-Sandbox)) { throw 'only in the Sandbox' } }

function Test-Administrator {
    $user = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
    $user.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Test-Network { [Net.NetworkInformation.NetworkInterface]::GetIsNetworkAvailable() }

# Without the two kinds that lead nowhere by themselves.
function Read-Adapters {
    @([Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() |
            Where-Object { 'Loopback', 'Tunnel' -notcontains "$($_.NetworkInterfaceType)" })
}

# An adapter that isn't plainly unconnected counts as a network, whatever Windows says in general.
function Get-NetworkAnswer([bool] $available, [object[]] $adapters) {
    if ($available) { return 'on' }
    foreach ($adapter in $adapters) {
        if ('Down', 'NotPresent', 'LowerLayerDown' -notcontains "$($adapter.OperationalStatus)") { return 'on' }
    }
    return 'off'
}

function Get-Uac {
    $key = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
    switch ("$(Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue | ForEach-Object { $_.EnableLUA })") {
        '1' { 'on' }
        '0' { 'off' }
        default { 'unknown' }
    }
}

# The question that the worker is asked too, about this script itself.
function Test-Elevated { [UmbrapenStart]::IsElevated() }
function Test-ProgramElevated([int] $process) { [UmbrapenStart]::IsProgramElevated($process) }
function Get-ProgramUser([int] $process) { [UmbrapenStart]::UserOf($process) }

# So that the other user's programs, too, can be looked into and ended. Without it, the lines about them would fail.
function Enable-Inspection {
    Assert-Sandbox
    try { [Diagnostics.Process]::EnterDebugMode() } catch { Write-Host "  no debug right: $($_.Exception.Message)" }
}

function Read-Cards { @(Get-CimInstance Win32_VideoController -ErrorAction Stop) }

# Only these three pass, because they don't reach the PC's card. The virtual card that does is Microsoft's too, so the maker
# says nothing (docs/raw-sources/ms-windows-sandbox-local-findings.md). An empty list isn't an answer.
function Get-GraphicsAnswer([object[]] $cards) {
    $harmless = 'Microsoft Basic Display Adapter', 'Microsoft Remote Display Adapter', 'Microsoft Hyper-V Video'
    if (@($cards).Count -eq 0) { return 'unknown' }
    foreach ($card in $cards) {
        if ($harmless -notcontains "$($card.Name)" -or "$($card.PNPDeviceID)" -match 'DEV_008E') { return 'found' }
    }
    return 'none'
}

function Test-Writable([string] $folder) {
    Assert-Sandbox
    try { [IO.File]::WriteAllText((Join-Path $folder 'tried.txt'), 'x'); return $true }
    catch { return $false }
}

# Every place where a program without its own .NET would look, and any other "dotnet" command.
function Find-DotNet([string[]] $roots) {
    foreach ($root in $roots) {
        if (Test-Path -LiteralPath (Join-Path $root 'dotnet')) { return 'found' }
    }
    if (Test-Path -LiteralPath 'HKLM:\SOFTWARE\dotnet\Setup\InstalledVersions') { return 'found' }
    if (Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue) { return 'found' }
    return 'missing'
}

function Find-VcRuntime([string[]] $folders) {
    foreach ($folder in $folders) {
        if (Test-Path -LiteralPath (Join-Path $folder 'vcruntime140.dll')) { return 'found' }
    }
    return 'missing'
}

function Find-Package([string] $sid) { @(Get-AppxPackage -Name 'UmbrapenTestOnly' -User $sid -ErrorAction Stop) }

function Get-ProgramName { 'Umbrapen' } # By itself, so that a test can put a made-up name in its place.
function Find-Program { @(Get-Process -Name (Get-ProgramName) -ErrorAction SilentlyContinue) }

function Stop-Program {
    Assert-Sandbox
    Find-Program | Stop-Process -Force -ErrorAction SilentlyContinue
    [void] (Wait-For { @(Find-Program).Count -eq 0 } 30)
}

function Get-CommandLine([int] $process) {
    # Nothing when it has ended already.
    "$(Get-CimInstance Win32_Process -Filter "ProcessId = $process" -ErrorAction Stop | ForEach-Object { $_.CommandLine })"
}

# After a crash Umbrapen starts itself again with this option (agent/src/App/AfterProblem.cs), and that window has the same title.
function Get-StartKind([string] $commandLine) {
    if (-not $commandLine) { return 'unknown' }
    if ($commandLine -like '*--after-problem*') { return 'after-problem' }
    return 'ordinary'
}

# Whether it became true in this many seconds.
function Wait-For([scriptblock] $what, [int] $seconds) {
    $end = [DateTime]::UtcNow.AddSeconds($seconds)
    while (-not (& $what)) {
        if ([DateTime]::UtcNow -gt $end) { return $false }
        Start-Sleep -Milliseconds 500
    }
    return $true
}

# Files and folders with this name anywhere on the drive: without the kit's own three folders, or only what is in those.
# One that is found twice, because a folder like "All Users" only leads to another one, counts once.
function Find-Names([string[]] $patterns, [string] $root = 'C:', [switch] $ofTheKit) {
    # "File Not Found" is an answer here. With 'Stop', Windows PowerShell would end the script over it.
    $ErrorActionPreference = 'Continue'
    $found = @(& "$env:SystemRoot\System32\cmd.exe" /d /c dir /s /b /a @($patterns | ForEach-Object { "$root\$_" }) 2>$null)
    $places = @{} # Without regard to capital letters, as Windows.
    foreach ($one in $found) {
        if (-not $one -or ($one -match '^C:\\Umbrapen(In|Out|Work)(\\|$)') -ne [bool] $ofTheKit) { continue }
        $cut = $one.LastIndexOf('\') # Not .NET's own way, which refuses very long names.
        $real = [UmbrapenLook]::RealFolder($one.Substring(0, $cut + 1)).TrimEnd('\') + $one.Substring($cut)
        if (-not $places.ContainsKey($real) -or $one -eq $real) { $places[$real] = $one }
    }
    @($places.Values)
}

# Those that lie where Windows keeps its own notes about programs: which ones started, and which ones crashed.
function Select-WindowsNotes([string[]] $names) {
    @($names | Where-Object { $_ -match '\\Windows\\Prefetch\\|\\Microsoft\\Windows\\WER\\' })
}

function Find-Dumps { Find-Names '*.dmp', '*.mdmp', '*.hdmp' }

# The list that Umbrapen itself reads (agent/src/Platform/Firewall.cs).
function Read-Rules {
    $policy = New-Object -ComObject HNetCfg.FwPolicy2 -ErrorAction Stop
    @($policy.Rules)
}

function Select-OwnRules([object[]] $rules) {
    @($rules | Where-Object {
            "$($_.Name) $($_.Description) $($_.Grouping) $($_.ApplicationName) $($_.LocalAppPackageId)" -match 'umbrapen'
        })
}

# The words are those of icftypes.h, as in agent/packaging/store-test/firewall-test.ps1.
function Get-Word([object] $value, [hashtable] $words) {
    if ($null -ne $value -and $words.ContainsKey([int] $value)) { return $words[[int] $value] }
    return "number-$value"
}

function Get-RuleAnswers($rule, [string] $programFolder) {
    $networks = [int] $rule.Profiles
    $path = [Environment]::ExpandEnvironmentVariables("$($rule.ApplicationName)")
    [ordered] @{
        'rule.program' = $(if ($path -eq (Join-Path $programFolder 'Umbrapen.exe')) { 'package' } else { 'other' })
        'rule.enabled' = $(if ($rule.Enabled) { 'yes' } else { 'no' })
        'rule.direction' = Get-Word $rule.Direction @{ 1 = 'in'; 2 = 'out' }
        'rule.action' = Get-Word $rule.Action @{ 0 = 'block'; 1 = 'allow' }
        'rule.protocol' = Get-Word $rule.Protocol @{ 6 = 'TCP'; 17 = 'UDP'; 256 = 'all' }
        'rule.port' = "$($rule.LocalPorts)"
        'rule.senders' = "$($rule.RemoteAddresses)"
        'rule.networks' = Get-Word $networks @{ 1 = 'domain'; 2 = 'private'; 4 = 'public'; 0x7FFFFFFF = 'all' }
        'rule.edge' = Get-Word $rule.EdgeTraversalOptions @{ 0 = 'deny'; 1 = 'allow'; 2 = 'program'; 3 = 'user' }
    }
}

# A list that can't be read stops the test, and doesn't count as empty.
function Read-Tasks { @(Get-ScheduledTask -ErrorAction Stop) }
function Read-Services { @(Get-CimInstance Win32_Service -ErrorAction Stop) }

# What $read finds. A place that isn't there holds nothing. One that is there and can't be read counts as a find, so that its
# line fails.
function Read-Place([string] $place, [scriptblock] $read) {
    try { & $read }
    catch [Management.Automation.ItemNotFoundException] { }
    catch {
        Write-Host "  can't be read: $place, $($_.Exception.Message)"
        'unreadable'
    }
}

function Get-StartTasksKey([string] $sid) {
    "$sid\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData"
}

# The start tasks that Windows keeps for this package.
function Find-StartTasks([string] $sid, $root = [Microsoft.Win32.Registry]::Users) {
    $all = $root.OpenSubKey((Get-StartTasksKey $sid)) # Nothing when it isn't there, an error when it can't be read.
    if ($null -eq $all) { return }
    foreach ($package in @($all.GetSubKeyNames() | Where-Object { $_ -like 'UmbrapenTestOnly_*' })) {
        $tasks = $all.OpenSubKey($package)
        foreach ($name in $tasks.GetSubKeyNames()) {
            if ($tasks.OpenSubKey($name).GetValueNames() -contains 'State') { $name }
        }
    }
}

# Everything that could start Umbrapen without a click: the Run keys, the Startup folders, tasks, services, and the start
# tasks that Windows keeps for packages. The worker's user is the one that Umbrapen runs as.
function Find-Autostart([hashtable] $worker) {
    foreach ($hive in "Registry::HKEY_USERS\$($worker.sid)", 'HKLM:') {
        foreach ($name in 'Run', 'RunOnce') {
            $key = "$hive\Software\Microsoft\Windows\CurrentVersion\$name"
            Read-Place $key {
                (Get-ItemProperty -LiteralPath $key -ErrorAction Stop | ForEach-Object { $_.PSObject.Properties }) |
                    Where-Object { "$($_.Name) $($_.Value)" -match 'umbrapen' } | ForEach-Object { $_.Name }
            }
        }
    }
    foreach ($folder in $worker.startup, [Environment]::GetFolderPath('CommonStartup', 'DoNotVerify')) {
        Read-Place $folder {
            Get-ChildItem -LiteralPath $folder -Force -ErrorAction Stop |
                Where-Object { $_.Name -match 'umbrapen' } | ForEach-Object { $_.Name }
        }
    }
    # Not every kind of task has a program, so each value of its actions is searched.
    Read-Tasks | Where-Object {
        $values = @($_.Actions | ForEach-Object { $_.CimInstanceProperties | ForEach-Object { $_.Value } })
        "$($_.TaskName) $($_.TaskPath) $values" -match 'umbrapen'
    } | ForEach-Object { $_.TaskName }
    Read-Services | Where-Object { "$($_.Name) $($_.PathName)" -match 'umbrapen' } | ForEach-Object { $_.Name }
    Read-Place "the packages' start tasks" { Find-StartTasks $worker.sid }
}

function Add-MadeUpStartTask([string] $sid, $root = [Microsoft.Win32.Registry]::Users) {
    Assert-Sandbox
    $root.CreateSubKey("$(Get-StartTasksKey $sid)\UmbrapenTestOnly_madeup\MadeUp").SetValue('State', 0)
}
function Remove-MadeUpStartTask([string] $sid, $root = [Microsoft.Win32.Registry]::Users) {
    Assert-Sandbox
    $root.DeleteSubKeyTree("$(Get-StartTasksKey $sid)\UmbrapenTestOnly_madeup", $false)
}

function Get-RunKey([string] $sid) {
    Assert-Sandbox # It makes the key when there is none.
    $key = "Registry::HKEY_USERS\$sid\Software\Microsoft\Windows\CurrentVersion\Run"
    if (-not (Test-Path -LiteralPath $key)) { [void] (New-Item -Path $key -Force) }
    return $key
}
function Add-MadeUpAutostart([string] $sid) {
    Assert-Sandbox
    Set-ItemProperty -LiteralPath (Get-RunKey $sid) -Name 'UmbrapenMadeUp' -Value 'nothing.exe'
}
function Remove-MadeUpAutostart([string] $sid) {
    Assert-Sandbox
    Remove-ItemProperty -LiteralPath (Get-RunKey $sid) -Name 'UmbrapenMadeUp'
}

# Why Windows refused. The two codes are TRUST_E_NOSIGNATURE and CERT_E_UNTRUSTEDROOT in the SDK's winerror.h.
function Get-RefusalReason([string] $message) {
    if ($message -match '0x800B0100') { return 'refused-no-signature' }
    if ($message -match '0x800B0109') { return 'refused-not-trusted' }
    return 'refused-otherwise'
}

# Runs this beside the script, and gives up after this time. What hangs is left alone: it ends with the Sandbox.
function Invoke-Within([scriptblock] $what, [string] $with, [int] $seconds) {
    Assert-Sandbox
    $shell = [PowerShell]::Create()
    [void] $shell.AddScript("`$ErrorActionPreference = 'Stop'; & { $what } `$args[0]").AddArgument($with)
    $run = $shell.BeginInvoke()
    if (-not $run.AsyncWaitHandle.WaitOne($seconds * 1000)) { throw (New-Stop 'order-timeout' "no end after $seconds seconds") }
    try { $shell.EndInvoke($run) } catch { throw $_.Exception.InnerException } # With the whole text, codes and all.
}

function Add-Package([string] $path) {
    Assert-Sandbox
    Invoke-Within { param($what) Add-AppxPackage -Path $what } $path 180
}
function Remove-Package([string] $fullName) {
    Assert-Sandbox
    Invoke-Within { param($what) Remove-AppxPackage -Package $what } $fullName 120
}

# An attempt without the package's identity would leave Umbrapen's plain folder, and later lines would blame the package.
function Clear-PlainData([hashtable] $worker) {
    Assert-Sandbox
    $plain = Join-Path $worker.localData 'Umbrapen'
    if (Test-Path -LiteralPath $plain) { Remove-Item -LiteralPath $plain -Recurse -Force }
}

# For the user who starts it. The limited worker is this script's own user, so the script does it, as in the first run.
function Install-Package([hashtable] $worker, [string] $path) {
    Assert-Sandbox
    try {
        if ($worker.way -ceq 'limited') { [void] (Add-Package $path) } else { [void] (Send-Order $worker @('install', $path) 180) }
        return 'done'
    }
    catch {
        Write-Host "  Windows says: $($_.Exception.Message)"
        return Get-RefusalReason $_.Exception.Message
    }
}

# The key and the certificate are made here and end with the Sandbox. The PC never sees them.
function New-Signer {
    Assert-Sandbox
    New-SelfSignedCertificate -Type Custom -Subject 'CN=UmbrapenTestOnly' -KeyUsage DigitalSignature `
        -FriendlyName 'Only inside this Sandbox' -CertStoreLocation 'Cert:\CurrentUser\My' `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
}

function Add-Signature([string] $tool, [string] $path, $signer) {
    Assert-Sandbox
    & $tool sign /fd SHA256 /sha1 $signer.Thumbprint $path | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'signtool failed' }
}

function Add-Trust($signer, [string] $folder) {
    Assert-Sandbox
    $file = Join-Path $folder 'signer.cer'
    [void] (Export-Certificate -Cert $signer -FilePath $file)
    [void] (Import-Certificate -FilePath $file -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople')
}

# Ordinary users may read, write and delete in it, and in what is made in it later.
function Add-UsersRights([string] $folder) {
    Assert-Sandbox
    & "$env:SystemRoot\System32\icacls.exe" $folder /grant '*S-1-5-32-545:(OI)(CI)M' | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'icacls failed' }
}

function Get-WorkerArguments([string] $folder) {
    "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File $(Join-Path $folder 'worker.ps1')"
}

# This script is an administrator, and Umbrapen refuses to run as one. In the Sandbox even a start through Explorer was an
# administrator's (the first run, 2026-12-30). So a worker without those rights starts it, and these are two ways to get
# one. docs/raw-sources/ms-windows-start-as-an-ordinary-user.md compares them with the ways that weren't taken.

# The Sandbox's own user, who is logged on at its desktop, without an administrator's rights.
function Start-LimitedWorker([string] $folder) {
    Assert-Sandbox
    [UmbrapenStart]::StartLimited("$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe", (Get-WorkerArguments $folder), $folder)
}

# A second user, who is no administrator at all. The password is made up here and ends with the Sandbox. Windows refused to
# start the installed program from its file for this one (the third run, 2026-12-30).
function Start-OtherUserWorker([string] $folder) {
    Assert-Sandbox
    if (-not (Test-Path variable:script:kitPassword)) { # Made once, also when a second worker is needed.
        $password = "aB1!$([Guid]::NewGuid().ToString('N'))"
        $user = New-LocalUser -Name 'KitUser' -Password (ConvertTo-SecureString $password -AsPlainText -Force)
        $script:kitPassword = $password
        try { Add-LocalGroupMember -SID 'S-1-5-32-545' -Member $user }
        catch { if ($_.FullyQualifiedErrorId -notlike 'MemberExists*') { throw } }
        # If this fails, the worker may still run, and start.window tells.
        try { [UmbrapenStart]::AllowOnDesktop($user.SID.Value) } catch { Write-Host "  the desktop: $($_.Exception.Message)" }
    }
    $shell = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
    [UmbrapenStart]::StartAs('KitUser', $script:kitPassword, $shell, (Get-WorkerArguments $folder), $folder)
}

function New-Worker([string] $way, [string] $from, [string] $folder) {
    Assert-Sandbox
    [void] (New-Item -ItemType Directory -Path $folder)
    foreach ($name in 'worker.ps1', 'start.ps1', 'Start.cs') { Copy-Item -LiteralPath (Join-Path $from $name) -Destination $folder }
    if ($way -ceq 'limited') { Start-LimitedWorker $folder } else { Start-OtherUserWorker $folder }
    # app and family are the installed program, and start is how it is started. first and count name the folders of later workers.
    @{ way = $way; from = $from; folder = $folder; first = $folder; count = 1; turn = 0; process = 0; hung = $false; variables = @{}
        app = ''; family = ''; start = 'file' }
}

function Stop-Worker([hashtable] $worker) {
    Assert-Sandbox
    if ($worker.process) { Stop-Process -Id $worker.process -Force -ErrorAction SilentlyContinue }
}

# The old one could still carry out its last order at any time, so it is ended first. The user, and what is known about the
# program, stay the same.
function Restart-Worker([hashtable] $worker) {
    Assert-Sandbox
    Write-Host "  a fresh worker for '$($worker.way)'"
    Stop-Worker $worker
    $worker.count++
    try {
        $fresh = New-Worker $worker.way $worker.from "$($worker.first)-$($worker.count)"
        $elevated, $null, $null, $null, $process = Send-Once $fresh @('who') 45
        if ($elevated -cne 'no') { throw 'it is an administrator' }
    }
    catch { throw (New-Stop 'no-worker' "no fresh worker: $($_.Exception.Message)") }
    $worker.folder = $fresh.folder
    $worker.turn = $fresh.turn
    $worker.process = [int] $process
    $worker.hung = $false
}

# A worker that never answered isn't asked again. A fresh one takes its place.
function Send-Order([hashtable] $worker, [string[]] $order, [int] $seconds) {
    Assert-Sandbox
    if ($worker.hung) { Restart-Worker $worker }
    Send-Once $worker $order $seconds
}

# Gives back the lines of the answer. An error there is an error here, with the same text. Something that hangs over an open
# window of Umbrapen's gets a second chance without Umbrapen.
function Send-Once([hashtable] $worker, [string[]] $order, [int] $seconds) {
    Assert-Sandbox
    $worker.turn++
    $file = Join-Path $worker.folder "order-$($worker.turn).txt"
    [IO.File]::WriteAllLines("$file.new", $order)
    [IO.File]::Move("$file.new", $file)
    $report = Join-Path $worker.folder "answer-$($worker.turn).txt"
    if (-not (Wait-For { Test-Path -LiteralPath $report } $seconds)) {
        Write-Host "  no answer to '$($order[0])' in $seconds seconds. Umbrapen is ended now"
        Stop-Program
        if (Wait-For { Test-Path -LiteralPath $report } $seconds) {
            throw (New-Stop 'order-timeout' "'$($order[0])' only came to an end without Umbrapen")
        }
        $worker.hung = $true
        throw (New-Stop 'order-timeout' "no answer to '$($order[0])'")
    }
    $state, $lines = [IO.File]::ReadAllLines($report)
    if ($state -cne 'ok') {
        $number = if ("$lines" -cmatch ' 0x([0-9A-F]{8})$') { $Matches[1] } else { '00000000' } # As worker.ps1 ends it.
        throw (New-Stop 'order-error' "$lines" $number)
    }
    return $lines
}

# An error with a short word for the results, from the list in kit.py. Its text is only shown in the Sandbox.
function New-Stop([string] $why, [string] $text, [string] $number = '00000000') {
    $stop = New-Object InvalidOperationException $text
    $stop.Data['kit.why'] = $why
    $stop.Data['kit.number'] = $number
    $stop
}

# The short word and the number of an error, for the results.
function Get-StopAnswers([Exception] $problem) {
    if ($problem.Data.Contains('kit.why')) { $problem.Data['kit.why']; $problem.Data['kit.number'] }
    else { 'other'; '{0:X8}' -f $problem.GetBaseException().HResult }
}

# As an ordinary user. The worker hands the variables on. Whether they arrived is what the hook reports. Only the installed
# program needs another way than its file: a copy without a package has none.
function Start-AsUser([hashtable] $worker, [string] $program) {
    Assert-Sandbox
    $kind = if ($program -eq $worker.app) { $worker.start } else { 'file' }
    $variables = @($worker.variables.Keys | ForEach-Object { "$_=$($worker.variables[$_])" })
    [void] (Send-Order $worker (@('start', $kind, $program, $worker.family) + $variables) 60)
}

function Uninstall-Package([hashtable] $worker, [string] $fullName) {
    Assert-Sandbox
    try {
        if ($worker.way -ceq 'limited') { [void] (Remove-Package $fullName) } else { [void] (Send-Order $worker @('remove', $fullName) 120) }
        return 'done'
    }
    catch {
        Write-Host "  Windows says: $($_.Exception.Message)"
        return 'refused'
    }
}

function Expand-Package([string] $package, [string] $folder) {
    Assert-Sandbox
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($package, $folder)
}

function Add-Helpers([string] $from, [string] $work) {
    Assert-Sandbox
    foreach ($name in 'Look.cs', 'Start.cs') { Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $from $name))) }
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $from 'Hook.cs'))) `
        -OutputAssembly (Join-Path $work 'hook.dll') -OutputType Library
}

function Get-Window([int] $process) { [UmbrapenLook]::WindowOf($process, 'Umbrapen') }
function Get-PackageOf([int] $process) { [UmbrapenLook]::PackageOf($process) }

function Get-ModulePath($process, [string] $name) {
    $process.Refresh()
    $found = @($process.Modules | Where-Object { $_.ModuleName -eq $name })
    if ($found.Count -eq 0) { return 'none' }
    return $found[0].FileName
}
