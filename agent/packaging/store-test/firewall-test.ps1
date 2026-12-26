#Requires -Version 5.1
#Requires -PSEdition Desktop
<#
.SYNOPSIS
Shows which firewall rule Windows makes from a package's manifest (docs/own-network-check.md, "Step 0").

.DESCRIPTION
  prepare   builds two versions of a test package into a git-ignored folder under bin, beside this script. It refuses to
            run as administrator, because a build runs a lot of code
  register  tells Windows about the first version, for your account only
  look      only reads: says whether the firewall has the wanted rule. Run it as often as you like
  update    replaces the first version by the second
  remove    takes the package away again, with its data and the folder

The package holds the pen test tool, which opens no port, and nothing starts it. So a rule for that program lets nobody
in. Whether Windows ties the rule to it is what the test finds out, so quit your own Umbrapen first.
register, update and remove say what they will do and wait for a typed yes. This script asks for no administrator rights,
adds no certificate, and doesn't change the firewall or developer mode itself: Windows makes the rule, if there is one.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 look
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)] [ValidateSet('prepare', 'register', 'look', 'update', 'remove')] [string] $Command
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$name = 'UmbrapenFirewallTestPackage' # The Identity in firewall\AppxManifest.xml.
$firstVersion = '1.0.0.0' # The one in the manifest.
$secondVersion = '1.1.0.0'
$program = 'PenTest.exe'
$port = '47810'
$bin = Join-Path $PSScriptRoot 'bin'
$root = Join-Path $bin 'firewall' # One folder in it for each version, so that an update changes the program's path.
$packagesData = Join-Path $env:LOCALAPPDATA 'Packages'
$repository = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).ProviderPath

. (Join-Path $PSScriptRoot 'common.ps1')

function Test-Administrator {
    $user = New-Object -TypeName Security.Principal.WindowsPrincipal -ArgumentList ([Security.Principal.WindowsIdentity]::GetCurrent())
    return $user.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# Windows' own words, for the note, without the folders of this PC. Windows writes a path also as a file:/// address.
function Get-Answer($problem) {
    $text = "$($problem.Exception.Message)"
    foreach ($folder in $repository, $env:USERPROFILE) {
        $text = $text -replace [regex]::Escape($folder.TrimEnd('\')).Replace('\\', '[\\/]+'), '(your folder)'
    }
    return $text
}

function Show-WayOut {
    Write-Host 'Do not go on with "update". Clean up now, in this same window:'
    Write-Host '  powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 remove'
    Write-Host '  powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 look'
    Write-Host 'When you are finished, turn developer mode off, if it was off before.'
    Write-Host 'All of it: docs/own-network-check.md, "The way out".'
}

# Callers put @() around these: an empty list comes out of a function as nothing at all.
function Find-Registered { Get-AppxPackage -Name $name -ErrorAction Stop }

function Find-PackageData {
    if (-not (Test-Path -LiteralPath $packagesData)) { return }
    Get-ChildItem -LiteralPath $packagesData -Directory | Where-Object { $_.Name -like "${name}_*" }
}

function Get-ManifestText([string] $version) {
    $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'firewall\AppxManifest.xml'))
    $text.Replace(" Version=""$firstVersion""", " Version=""$version""")
}

# What a rule says about itself, without its values: is it about this test?
function Test-Mention([object[]] $words) {
    foreach ($word in $words) {
        if ("$word".IndexOf($name, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return $true }
        if ("$word" -eq 'Umbrapen firewall test package') { return $true }
    }
    return $false
}

function Test-OwnFolder([string] $path) {
    [Environment]::ExpandEnvironmentVariables($path).StartsWith("$root\", [StringComparison]::OrdinalIgnoreCase)
}

# The list that Umbrapen reads (agent/src/Platform/Firewall.cs), so this sees what Umbrapen would see.
function Read-Rules {
    try {
        $policy = New-Object -ComObject HNetCfg.FwPolicy2 -ErrorAction Stop
        $all = @($policy.Rules)
    }
    catch { $all = @() }
    # A PC always has rules. An empty list would look like "no rule".
    if ($all.Count -eq 0) { throw 'no rules' }
    $own = @($all | Where-Object {
            (Test-OwnFolder "$($_.ApplicationName)") -or
            (Test-Mention $_.Name, $_.Description, $_.Grouping, $_.ApplicationName, $_.LocalAppPackageId)
        })
    return @{ Total = $all.Count; Own = $own }
}

# The internal names, which only PowerShell's own list has. Removing by the shown name could take another rule.
function Find-RuleNames {
    $programs = @(Get-NetFirewallApplicationFilter -PolicyStore ActiveStore -ErrorAction Stop |
            Where-Object { Test-OwnFolder "$($_.Program)" } | ForEach-Object { $_.InstanceID })
    $mentions = @(Get-NetFirewallRule -PolicyStore ActiveStore -ErrorAction Stop |
            Where-Object { Test-Mention $_.Name, $_.DisplayName, $_.Description, $_.Group } | ForEach-Object { $_.Name })
    $programs + $mentions | Select-Object -Unique
}

# For the reader: which program, never its path.
function Get-ProgramText([string] $path) {
    if ($path -eq '') { return 'none' }
    $path = [Environment]::ExpandEnvironmentVariables($path)
    foreach ($version in $firstVersion, $secondVersion) {
        if ($path -eq (Join-Path $root "$version\$program")) { return "the test program, version $version" }
    }
    return 'another one'
}

function Get-NetworkText([int] $profiles) {
    if ($profiles -eq 0x7FFFFFFF) { return 'all' }
    $kinds = @(if ($profiles -band 1) { 'domain' }; if ($profiles -band 2) { 'private' }; if ($profiles -band 4) { 'public' })
    return $kinds -join ' and '
}

function Get-Word([object] $value, [hashtable] $words) {
    if ($null -ne $value -and $words.ContainsKey([int] $value)) { return $words[[int] $value] }
    return "number $value"
}

# The wanted form is rule F2 of docs/own-network-check.md. The values are those of icftypes.h.
function Get-Differences($rule, [string] $version) {
    $fields = @(
        @('switched on', 'yes', $(if ($rule.Enabled) { 'yes' } else { 'no' })),
        @('direction', 'in', (Get-Word $rule.Direction @{ 1 = 'in'; 2 = 'out' })),
        @('action', 'allow', (Get-Word $rule.Action @{ 0 = 'block'; 1 = 'allow' })),
        @('protocol', 'TCP', (Get-Word $rule.Protocol @{ 6 = 'TCP'; 17 = 'UDP'; 256 = 'all' })),
        @('port', $port, "$($rule.LocalPorts)"),
        @('who may connect', '*', "$($rule.RemoteAddresses)"),
        @('networks', 'private', (Get-NetworkText $rule.Profiles)),
        @('edge traversal', 'deny', (Get-Word $rule.EdgeTraversalOptions @{
                    0 = 'deny'; 1 = 'allow'; 2 = 'the program decides'; 3 = 'the user decides'
                })),
        @('program', "the test program, version $version", (Get-ProgramText "$($rule.ApplicationName)"))
    )
    foreach ($field in $fields) {
        if ($field[1] -ne $field[2]) { "$($field[0]): wanted $($field[1]), found $($field[2])" }
    }
}

# Limits that F2 doesn't speak of. They make a rule narrower, and Umbrapen doesn't read them.
function Get-OtherLimits($rule) {
    if ("$($rule.LocalUserOwner)" -ne '') { 'an owner (one account)' }
    if ("$($rule.LocalAppPackageId)" -ne '') { 'a package' }
    if ("$($rule.RemotePorts)" -notin '', '*') { 'limited ports of the sender' }
    if ("$($rule.LocalAddresses)" -notin '', '*') { 'limited addresses of this PC' }
    if ("$($rule.InterfaceTypes)" -notin '', 'All') { 'limited kinds of adapters' }
}

function Show-RemoveCommands([string[]] $names) {
    # Nothing that PowerShell could read as more than one name, and no path.
    $safe = @($names | Where-Object { $_ -match '^[\w{}.~ -]+$' })
    foreach ($one in $safe) {
        Write-Host 'To remove it, open PowerShell with "Run as administrator" and type exactly:'
        Write-Host "  Remove-NetFirewallRule -PolicyStore PersistentStore -Name '$one'"
        Write-Host 'Then run "look" once more.'
    }
    if ($safe.Count -gt 0 -and $safe.Count -eq $names.Count) { return }
    Write-Host 'There is no safe command for it, so switch it off by hand. Open "Windows Defender Firewall with Advanced Security"'
    Write-Host 'as administrator. Under "Inbound Rules" and "Outbound Rules", find the rule whose name is "Umbrapen firewall test'
    Write-Host 'package", or whose program is in store-test\bin\firewall. Click it with the right button and choose "Disable Rule".'
}

function Invoke-Look {
    try {
        $registered = @(Find-Registered)
        $rules = Read-Rules
        $names = @(Find-RuleNames)
    }
    catch {
        Write-Host 'The packages or the firewall rules could not be read, so this says nothing. Run "look" once more.'
        Write-Host 'The same again?'
        Show-WayOut
        exit 1
    }
    $version = if ($registered.Count -gt 0) { "$($registered[0].Version)" } else { '' }
    $own = @($rules.Own)

    Write-Host "This window runs as administrator: $(if (Test-Administrator) { 'yes' } else { 'no' })"
    Write-Host "The test package: $(if ($version) { "version $version" } else { 'not registered' })"
    Write-Host "Firewall rules on this PC: $($rules.Total)"
    Write-Host "Rules of this test: $($own.Count)"
    if ($names.Count -ne $own.Count) { Write-Host "  PowerShell's own list has $($names.Count). Write that down too." }

    $isRight = $own.Count -eq 1
    $number = 0
    foreach ($rule in $own) {
        $number++
        # Without a package there is no right version, so only the other fields say something.
        $wanted = if ($version) { $version } else { $secondVersion }
        $differences = @(Get-Differences $rule $wanted | Where-Object { $version -or $_ -notlike 'program:*' })
        if ($differences.Count -gt 0) { $isRight = $false }
        Write-Host "  Rule $number$(if ($differences.Count -eq 0) { ' has the wanted form.' } else { ' differs:' })"
        foreach ($line in $differences) { Write-Host "    $line" }
        $limits = @(Get-OtherLimits $rule)
        if ($limits.Count -gt 0) { Write-Host "    It also has: $($limits -join ', ')" }
    }

    Write-Host ''
    if ($version -and $own.Count -eq 0) {
        Write-Host 'RESULT: Windows made no rule that names this package or its program.'
        Write-Host 'Is the number of rules on this PC higher than in your note? Then write that down too.'
        Show-WayOut
    }
    elseif ($version -and $isRight) { Write-Host 'RESULT: exactly one rule, in the wanted form.' }
    elseif ($version) {
        Write-Host 'RESULT: not as wanted. Copy every line above into your note.'
        Show-WayOut
    }
    elseif ($own.Count -eq 0 -and $names.Count -eq 0) {
        Write-Host 'RESULT: nothing that names this test is in the firewall.'
        Write-Host 'Compare the number of rules on this PC with the first one in your note.'
    }
    else {
        $count = [Math]::Max($own.Count, $names.Count)
        Write-Host "RESULT: $count $(if ($count -eq 1) { 'rule' } else { 'rules' }) stayed, although the package is gone."
        Show-RemoveCommands $names
    }
}

function Invoke-Prepare {
    if (@(Find-Registered).Count -gt 0) {
        Stop-Here 'Windows still uses the last package of this test. Run this script with "remove" first.'
    }
    if (Test-Administrator) {
        Stop-Here 'Run "prepare" in an ordinary PowerShell window, not as administrator: a build runs a lot of code.'
    }
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }

    # From agent\, where global.json pins the SDK. Locked, so that no packages.lock.json changes.
    Set-Location -LiteralPath (Join-Path $repository 'agent')
    $first = Join-Path $root $firstVersion
    $second = Join-Path $root $secondVersion
    & dotnet publish 'tools\PenTest\Umbrapen.PenTest.csproj' -c Debug -o $first -p:RestoreLockedMode=true -m:4 -nodeReuse:false
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $first $program))) {
        Write-Host 'The build failed, so there is no package. See the messages above.'
        exit 1
    }
    Save-Logos $first
    Copy-Item -LiteralPath $first -Destination $second -Recurse
    foreach ($version in $firstVersion, $secondVersion) {
        [IO.File]::WriteAllText((Join-Path $root "$version\AppxManifest.xml"), (Get-ManifestText $version))
    }
    Write-Host 'Ready: two versions of the test package, in bin\firewall beside this script.'
    Write-Host 'Windows does not know them yet. The next steps are "look" and then "register".'
}

# For register and update: hands one of the two folders to Windows.
function Invoke-Add([string] $version, [string] $what) {
    $folder = Join-Path $root $version
    $manifest = Join-Path $folder 'AppxManifest.xml'
    foreach ($file in $manifest, (Join-Path $folder $program), (Join-Path $folder 'logos\tile.png')) {
        if (-not (Test-Path -LiteralPath $file)) {
            Stop-Here 'There is no complete package yet. Run this script with "prepare" first.'
        }
    }
    # The manifest says what Windows opens, so it must be the one that was reviewed.
    if ([IO.File]::ReadAllText($manifest) -cne (Get-ManifestText $version)) {
        Stop-Here "The package's manifest isn't the one in this repository. Run this script with ""prepare"" again."
    }
    if (-not (Test-DeveloperMode)) {
        Stop-Here ('Developer mode is off, and Windows only takes a package from a folder when it is on. This script does not ' +
            'turn it on. docs/store-package-test.md says where the switch is and what it changes.')
    }

    Write-Host $what
    Write-Host 'Windows may add one firewall rule for its program: TCP port 47810, on private networks. The program opens no port'
    Write-Host 'and is not started. Your own Umbrapen should not run now. Do not move or delete the folder bin before "remove".'
    Assert-Yes
    try { Add-AppxPackage -Register $manifest -ErrorAction Stop }
    catch {
        Write-Host 'Windows did not take the package. That is a result too: copy its answer into your note.'
        Write-Host "  $(Get-Answer $_)"
        Show-WayOut
        exit 1
    }
    if (@(Find-Registered | Where-Object { "$($_.Version)" -eq $version }).Count -eq 0) {
        Write-Host 'Windows gave no error, but does not list this version. Write this down.'
        Show-WayOut
        exit 1
    }
    Write-Host 'Done. The next step is "look".'
}

function Invoke-Register {
    if (@(Find-Registered).Count -gt 0) { Stop-Here 'It is registered already.' }
    try { $left = @((Read-Rules).Own) } catch { Stop-Here "Windows Firewall's rules could not be read. Try once more." }
    if ($left.Count -gt 0) {
        Stop-Here 'A rule of an earlier test is still there and would spoil the result. Run "look": it says how to remove it.'
    }
    Invoke-Add $firstVersion 'This will tell Windows, for your account only, about version 1.0.0.0 of the test package.'
}

function Invoke-Update {
    if (@(Find-Registered | Where-Object { "$($_.Version)" -eq $firstVersion }).Count -eq 0) {
        Stop-Here "The first version isn't registered, so there is nothing to update."
    }
    Invoke-Add $secondVersion 'This will replace version 1.0.0.0 of the test package by version 1.1.0.0, for your account only.'
}

function Invoke-Remove {
    $registered = @(Find-Registered)
    $data = @(Find-PackageData)
    $hasFolder = Test-Path -LiteralPath $root
    if ($registered.Count -eq 0 -and $data.Count -eq 0 -and -not $hasFolder) {
        Write-Host 'There is nothing to remove.'
        return
    }

    Write-Host 'This will remove:'
    foreach ($one in $registered) { Write-Host "  the package $($one.PackageFullName), from your account" }
    if ($data.Count -gt 0) { Write-Host '  its data, which Windows keeps for each package' }
    if ($hasFolder) { Write-Host '  the folder bin\firewall beside this script' }
    Assert-Yes

    try { foreach ($one in $registered) { Remove-AppxPackage -Package $one.PackageFullName -ErrorAction Stop } }
    catch {
        Write-Host 'Windows did not remove the package. Copy its answer into your note, restart the PC and run "remove" again.'
        Write-Host "  $(Get-Answer $_)"
        exit 1
    }
    if (@(Find-Registered).Count -gt 0) {
        Write-Host 'Windows still lists the package. Restart the PC and run "remove" again.'
        exit 1
    }
    # Windows removes the data by itself. This is for what it left.
    $left = @($root) + @(Find-PackageData | ForEach-Object { $_.FullName }) | Where-Object { Test-Path -LiteralPath $_ }
    $isStuck = $false
    foreach ($path in $left) {
        try { Remove-Item -LiteralPath $path -Recurse -Force -ErrorAction Stop } catch { $isStuck = $true }
    }
    if ($isStuck) {
        Write-Host 'The package is gone, but a folder of it is in use. Restart the PC and run "remove" again.'
        exit 1
    }
    Write-Host 'Done: the package is gone. The next step is "look", to see whether its rule is gone too.'
    Write-Host 'When you are finished, turn developer mode off, if it was off before, and take the second look at SSH.'
}

Assert-NoLink $bin, $root
switch ($Command) {
    'prepare' { Invoke-Prepare }
    'register' { Invoke-Register }
    'look' { Invoke-Look }
    'update' { Invoke-Update }
    'remove' { Invoke-Remove }
}
