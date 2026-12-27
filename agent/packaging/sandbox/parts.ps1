# What inside.ps1 asks Windows and has it do. Functions only: reading this file does nothing.
# Several of them install, remove or crash things. They are for the Sandbox, and inside.ps1 checks that first.

# Windows' own answer for the account too, because anybody can set the variable.
function Get-Place {
    $account = [Security.Principal.WindowsIdentity]::GetCurrent().Name.Split('\')[-1]
    "$env:USERNAME|$account|$PSScriptRoot"
}

function Test-Administrator {
    $user = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
    $user.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Test-Network { [Net.NetworkInformation.NetworkInterface]::GetIsNetworkAvailable() }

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

function Find-Package { @(Get-AppxPackage -Name 'UmbrapenTestOnly' -ErrorAction Stop) }

function Find-Program { @(Get-Process -Name 'Umbrapen' -ErrorAction SilentlyContinue) }

function Stop-Program {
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

# Files and folders with this name anywhere on the drive. The kit's own three folders don't count.
function Find-Names([string[]] $patterns, [string] $root = 'C:') {
    # "File Not Found" is an answer here. With 'Stop', Windows PowerShell would end the script over it.
    $ErrorActionPreference = 'Continue'
    $found = @(& "$env:SystemRoot\System32\cmd.exe" /d /c dir /s /b /a @($patterns | ForEach-Object { "$root\$_" }) 2>$null)
    @($found | Where-Object { $_ -and $_ -notmatch '^C:\\Umbrapen(In|Out|Work)(\\|$)' })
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

# Everything that could start Umbrapen without a click: the Run keys, the Startup folders, tasks, services, and the start
# tasks that Windows keeps for packages.
function Find-Autostart {
    foreach ($hive in 'HKCU:', 'HKLM:') {
        foreach ($key in 'Run', 'RunOnce') {
            $values = Get-ItemProperty -LiteralPath "$hive\Software\Microsoft\Windows\CurrentVersion\$key" -ErrorAction SilentlyContinue
            if ($null -eq $values) { continue }
            $values.PSObject.Properties | Where-Object { "$($_.Name) $($_.Value)" -match 'umbrapen' } | ForEach-Object { $_.Name }
        }
    }
    foreach ($folder in 'Startup', 'CommonStartup') {
        Get-ChildItem -LiteralPath ([Environment]::GetFolderPath($folder)) -Force -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match 'umbrapen' } | ForEach-Object { $_.Name }
    }
    # Not every kind of task has a program, so each value of its actions is searched.
    Read-Tasks | Where-Object {
        $values = @($_.Actions | ForEach-Object { $_.CimInstanceProperties | ForEach-Object { $_.Value } })
        "$($_.TaskName) $($_.TaskPath) $values" -match 'umbrapen'
    } | ForEach-Object { $_.TaskName }
    Read-Services | Where-Object { "$($_.Name) $($_.PathName)" -match 'umbrapen' } | ForEach-Object { $_.Name }
    $tasks = 'HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData'
    Get-ChildItem -Path "$tasks\UmbrapenTestOnly_*\*" -ErrorAction SilentlyContinue |
        Where-Object { $_.Property -contains 'State' } | ForEach-Object { $_.PSChildName }
}

function Get-RunKey {
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    if (-not (Test-Path -LiteralPath $key)) { [void] (New-Item -Path $key) }
    return $key
}
function Add-MadeUpAutostart { Set-ItemProperty -LiteralPath (Get-RunKey) -Name 'UmbrapenMadeUp' -Value 'nothing.exe' }
function Remove-MadeUpAutostart { Remove-ItemProperty -LiteralPath (Get-RunKey) -Name 'UmbrapenMadeUp' }

# Why Windows refused. The two codes are TRUST_E_NOSIGNATURE and CERT_E_UNTRUSTEDROOT in the SDK's winerror.h.
function Get-RefusalReason([string] $message) {
    if ($message -match '0x800B0100') { return 'refused-no-signature' }
    if ($message -match '0x800B0109') { return 'refused-not-trusted' }
    return 'refused-otherwise'
}

function Install-Package([string] $path) {
    try { Add-AppxPackage -Path $path -ErrorAction Stop; return 'done' }
    catch {
        Write-Host "  Windows says: $($_.Exception.Message)"
        return Get-RefusalReason ('{0} 0x{1:X8}' -f $_.Exception.Message, $_.Exception.HResult)
    }
}

# The key and the certificate are made here and end with the Sandbox. The PC never sees them.
function New-Signer {
    New-SelfSignedCertificate -Type Custom -Subject 'CN=UmbrapenTestOnly' -KeyUsage DigitalSignature `
        -FriendlyName 'Only inside this Sandbox' -CertStoreLocation 'Cert:\CurrentUser\My' `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
}

function Add-Signature([string] $tool, [string] $path, $signer) {
    & $tool sign /fd SHA256 /sha1 $signer.Thumbprint $path | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'signtool failed' }
}

function Add-Trust($signer, [string] $folder) {
    $file = Join-Path $folder 'signer.cer'
    [void] (Export-Certificate -Cert $signer -FilePath $file)
    [void] (Import-Certificate -FilePath $file -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople')
}

# Windows keeps the user's variables in the registry and gives them to what starts afterwards. Whether they arrived is what
# the hook reports.
function Set-KitVariables([hashtable] $values) {
    foreach ($name in $values.Keys) { [Environment]::SetEnvironmentVariable($name, $values[$name], 'User') }
}

# Through the desktop's own Explorer, as a click would do it. This script is an administrator, and Umbrapen refuses to run as
# one.
function Start-AsUser([string] $target) { Start-Process -FilePath "$env:SystemRoot\explorer.exe" -ArgumentList $target }

function Uninstall-Package([string] $fullName) {
    try { Remove-AppxPackage -Package $fullName -ErrorAction Stop; return 'done' }
    catch {
        Write-Host "  Windows says: $($_.Exception.Message)"
        return 'refused'
    }
}

function Expand-Package([string] $package, [string] $folder) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($package, $folder)
}

function Add-Helpers([string] $from, [string] $work) {
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $from 'Look.cs')))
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
