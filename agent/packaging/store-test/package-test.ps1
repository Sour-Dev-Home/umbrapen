#Requires -Version 5.1
#Requires -PSEdition Desktop
<#
.SYNOPSIS
Runs Umbrapen or its pen test as a Windows package (docs/store-package-test.md and docs/own-network-check.md).

.DESCRIPTION
  prepare   builds the package into a git-ignored folder under bin, beside this script
  register  tells Windows about that folder, for your account only
  remove    takes it away again, with its data and the folder
Only with attack, which has two versions:
  look      only reads: the version, what runs, the port and the firewall rule. Run it as often as you like
  update    replaces the first version by the second

There are three packages, and each command is about one of them:
  pen       the small test, and what you get without a second word: the pen test tool alone, as the command
            umbrapen-pen-test. It needs no iPad and no firewall rule
  app       the later step: all of Umbrapen, in the Start menu
  attack    only for the attack test (docs/own-network-check.md): all of Umbrapen, built as people get it, with its own
            .NET, but with the switch that takes a firewall rule for any sender. Windows makes that rule from the package.
            It has the same name as app, so only one of the two can be registered

register, update and remove say what they will do and wait for a typed yes. No command needs administrator rights, adds a
certificate, or changes the firewall or developer mode itself. It never starts or stops a program of the test.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 prepare

.EXAMPLE
powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 prepare app
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)] [ValidateSet('prepare', 'register', 'look', 'update', 'remove')] [string] $Command,
    [Parameter(Position = 1)] [ValidateSet('pen', 'app', 'attack')] [string] $Which = 'pen'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$isAttack = $Which -eq 'attack'
$isApp = $isAttack -or $Which -eq 'app' # All of Umbrapen, and not the small test.
# Always said, because MSBuild takes variables of the window too. With it, the build has a folder of its own
# (agent\Directory.Build.props), and no other package may get the switch.
$switchOption = "-p:UmbrapenAttackTest=$(if ($isAttack) { 'true' } else { 'false' })"
# The attack test needs what people get: a release with its own .NET (scripts/check.sh, package_steps).
$kindOfBuild = if ($isAttack) { @('-c', 'Release', '-p:SelfContainedRelease=true') } else { @('-c', 'Debug') }
$shown = if ($isAttack) { 'Umbrapen attack test' } else { 'Umbrapen package test' }
if ($isApp) {
    $name = 'UmbrapenPackageTest' # The Identity in app\AppxManifest.xml and attack\AppxManifest.xml.
    $project = 'src\App\Umbrapen.App.csproj'
    $process = 'Umbrapen'
    # A release has no page, and coreclr.dll is its own .NET.
    $needed = 'Umbrapen.exe', $(if ($isAttack) { 'coreclr.dll' } else { 'page\index.html' })
    $again = " $Which" # What to type after a command of this script.
}
else {
    $name = 'UmbrapenPenTestPackage' # The Identity in pen\AppxManifest.xml.
    $project = 'tools\PenTest\Umbrapen.PenTest.csproj'
    $process = 'PenTest'
    $needed = @('PenTest.exe')
    $again = ''
}
$bin = Join-Path $PSScriptRoot 'bin'
$artifacts = Join-Path (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).ProviderPath 'agent\artifacts'
$switchedBuild = Join-Path $artifacts 'attack-test' # What only the attack test leaves there.
$package = Join-Path $bin $Which
$firstVersion = '1.0.0.0' # The one in every manifest here.
$secondVersion = '1.1.0.0' # Only of the attack test.
$packagesData = Join-Path $env:LOCALAPPDATA 'Packages'
$ownData = Join-Path $env:LOCALAPPDATA 'Umbrapen' # OwnFolder.cs, without a package
$keptData = 'Umbrapen-before-test'

. (Join-Path $PSScriptRoot 'common.ps1')

# Callers put @() around it: an empty list comes out of a function as nothing at all.
function Find-Registered { Get-AppxPackage -Name $name -ErrorAction Stop }

# What Windows keeps for the package: one folder, named after it and a short code made from the publisher.
function Find-PackageData {
    if (-not (Test-Path -LiteralPath $packagesData)) { return }
    Get-ChildItem -LiteralPath $packagesData -Directory | Where-Object { $_.Name -like "${name}_*" }
}

# The attack test has a folder for each version, so that an update changes the program's path, as the Store's does.
function Get-Folder([string] $version) { if ($isAttack) { Join-Path $package $version } else { $package } }

function Get-ManifestText([string] $version) {
    $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "$Which\AppxManifest.xml"))
    $text.Replace(" Version=""$firstVersion""", " Version=""$version""")
}

function Assert-NotRunning {
    if (@(Get-Process -Name $process -ErrorAction SilentlyContinue).Count -eq 0) { return }
    if ($isApp) { Stop-Here 'Umbrapen is running. Quit it first: right-click its icon near the clock and choose "Quit".' }
    Stop-Here 'The pen test is running. Wait until it is done, or press Ctrl+C in its window.'
}

# The attack test's result counts for a release, so it must be about one commit that others can look up. A refusal and not a
# warning, because the build's many lines would hide one.
function Get-CleanCommit([string] $root) {
    $commit = & git -C $root rev-parse HEAD
    $isKnown = $LASTEXITCODE -eq 0
    $changes = & git -C $root status --short --untracked-files=normal
    if (-not $isKnown -or $LASTEXITCODE -ne 0) { Stop-Here 'Git could not say which commit this is, so the test would prove nothing.' }
    if ($changes) {
        Stop-Here ('The files here are not exactly a commit, so nobody could say later what was tested. "git status --short" shows ' +
            'what is different. Delete nothing for this: ask.')
    }
    return "$commit"
}

function Invoke-Prepare {
    if (@(Find-Registered).Count -gt 0) {
        Stop-Here "Windows still uses the last package of this test. Run this script with ""remove$again"" first."
    }
    $root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).ProviderPath
    if ($Which -eq 'app' -and -not (Test-Path -LiteralPath (Join-Path $root 'web\dist\index.html'))) {
        Stop-Here 'The page for the iPad is missing. Build it first: "pnpm build" in the folder web.'
    }
    $commit = if ($isAttack) { Get-CleanCommit $root }
    if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package -Recurse -Force }

    # From agent\, where global.json pins the SDK. Locked, so that no packages.lock.json changes.
    Set-Location -LiteralPath (Join-Path $root 'agent')
    $first = Get-Folder $firstVersion
    & dotnet publish $project $kindOfBuild -o $first -p:RestoreLockedMode=true -m:4 -nodeReuse:false $switchOption
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'The build failed, so there is no package. See the messages above.'
        exit 1
    }

    foreach ($file in $needed) {
        if (-not (Test-Path -LiteralPath (Join-Path $first $file))) {
            Write-Host "The package isn't complete: $file is missing."
            exit 1
        }
    }
    Save-Logos $first
    if ($isAttack) {
        $second = Get-Folder $secondVersion
        Copy-Item -LiteralPath $first -Destination $second -Recurse
        [IO.File]::WriteAllText((Join-Path $second 'AppxManifest.xml'), (Get-ManifestText $secondVersion))
    }
    [IO.File]::WriteAllText((Join-Path $first 'AppxManifest.xml'), (Get-ManifestText $firstVersion))
    Write-Host "Ready: $package"
    if ($commit) { Write-Host "Built from commit $commit" }
    Write-Host "Windows does not know it yet. The next step is ""register$again""."
}

# For register and update: may this folder be handed to Windows now?
function Assert-Ready([string] $version) {
    $folder = Get-Folder $version
    foreach ($file in @('AppxManifest.xml', 'logos\tile.png') + $needed) {
        if (-not (Test-Path -LiteralPath (Join-Path $folder $file))) {
            Stop-Here "There is no complete package yet. Run this script with ""prepare$again"" first."
        }
    }
    # The manifest says what Windows grants, so it must be the one that was reviewed.
    if ([IO.File]::ReadAllText((Join-Path $folder 'AppxManifest.xml')) -cne (Get-ManifestText $version)) {
        Stop-Here "The package's manifest isn't the one in this repository. Run this script with ""prepare$again"" again."
    }
    if (-not (Test-DeveloperMode)) {
        Stop-Here ('Developer mode is off, and Windows only takes a package from a folder when it is on. This script does not ' +
            'turn it on. docs/store-package-test.md says where the switch is and what it changes.')
    }
    Assert-NotRunning
    # A packaged program opens and changes the files that are there already, so the test would change the real list of iPads.
    if ($isApp -and (Test-Path -LiteralPath $ownData) -and (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA $keptData))) {
        Stop-Here ("Both $ownData and $keptData exist, so an earlier test wasn't undone. Don't rename or merge them now. " +
            'First do steps 6 and 7 of "Undo everything" in docs/store-package-test.md.')
    }
    if ($isApp -and (Test-Path -LiteralPath $ownData)) {
        Stop-Here ("Your own Umbrapen keeps its iPads and settings in $ownData, and the test could change them. " +
            "Rename that folder to $keptData first. After the test, name it Umbrapen again.")
    }
}

function Invoke-Register {
    if (@(Find-Registered).Count -gt 0) { Stop-Here 'It is registered already.' }
    Assert-Ready $firstVersion

    Write-Host 'This will tell Windows, for your account only, about the program in this folder:'
    Write-Host "  $(Get-Folder $firstVersion)"
    if ($isApp) { Write-Host "It will be in the Start menu, as ""$shown""." }
    else { Write-Host 'You can then type the command umbrapen-pen-test in a terminal. Nothing is added to the Start menu.' }
    if ($isAttack) {
        Write-Host 'Windows will add one firewall rule for this program: TCP port 47810, on private networks, from any sender.'
        Write-Host 'So only Umbrapen itself keeps other networks out while it shows a code or waits for an iPad.'
    }
    Write-Host "It is not started. Do not move or delete the folder until you ran ""remove$again""."
    Assert-Yes
    Add-AppxPackage -Register (Join-Path (Get-Folder $firstVersion) 'AppxManifest.xml') -ErrorAction Stop
    if (@(Find-Registered).Count -eq 0) {
        Write-Host "Windows gave no error, but does not list the package. Run ""remove$again"", and write this down."
        exit 1
    }
    if ($isApp) {
        Write-Host "Done. Start ""$shown"" from the Start menu, not from the folder."
        Write-Host "Do not give $keptData its old name back before you ran ""remove$again"": the test would change your own files."
    }
    else { Write-Host 'Done. Type: umbrapen-pen-test self' }
}

function Assert-Attack {
    if (-not $isAttack) { Stop-Here "Only the attack test has this. Run this script with ""$Command attack""." }
}

function Invoke-Update {
    Assert-Attack
    # app has the same name, so the version alone doesn't tell.
    if (@(Find-Registered | Where-Object { (Get-VersionOf "$($_.InstallLocation)\") -eq $firstVersion }).Count -eq 0) {
        Stop-Here 'The first version of the attack test is not registered, so there is nothing to update.'
    }
    Assert-Ready $secondVersion
    Write-Host "This will replace version $firstVersion of ""$shown"" by version $secondVersion, for your account only."
    Write-Host 'Its paired iPad should stay. Your own Umbrapen is not part of this.'
    Assert-Yes
    Add-AppxPackage -Register (Join-Path (Get-Folder $secondVersion) 'AppxManifest.xml') -ErrorAction Stop
    if (@(Find-Registered | Where-Object { (Get-VersionOf "$($_.InstallLocation)\") -eq $secondVersion }).Count -eq 0) {
        Write-Host 'Windows gave no error, but does not list the second version. Write this down, and run "remove attack".'
        exit 1
    }
    Write-Host 'Done. The next step is "look attack".'
}

# Which version's folder a path is in, and nothing for any other place.
function Get-VersionOf([string] $path) {
    foreach ($version in $firstVersion, $secondVersion) {
        if (Test-InFolder $path (Get-Folder $version)) { return $version }
    }
}

# For the reader: which program, never its path.
function Get-ProgramText([string] $path) {
    if ($path -eq '') { return 'none' }
    $version = Get-VersionOf $path
    if ($version -and $path -like '*\Umbrapen.exe') { return "the test's, version $version" }
    return 'another one'
}

function Invoke-Look {
    Assert-Attack
    try {
        $registered = @(Find-Registered)
        $own = @((Read-Rules $package $name $shown).Own)
        # A PC always listens on something. An empty list would look like a closed port.
        $ports = @(Get-NetTCPConnection -State Listen -ErrorAction Stop)
        if ($ports.Count -eq 0) { throw 'no ports' }
    }
    catch {
        Write-Host 'Windows could not be asked, so this says nothing. Run "look attack" once more.'
        exit 1
    }
    $running = @(Get-Process -Name $process -ErrorAction SilentlyContinue | ForEach-Object { Get-ProgramText "$($_.Path)" })
    $isOpen = @($ports | Where-Object { "$($_.LocalPort)" -eq $port }).Count -gt 0
    $installed = if ($registered.Count -gt 0) { Get-ProgramText "$($registered[0].InstallLocation)\Umbrapen.exe" } else { 'none' }
    Write-Host "Installed: $installed"
    Write-Host "Running: $(if ($running.Count -gt 0) { $running -join ' and ' } else { 'none' })"
    Write-Host "Port ${port}: $(if ($isOpen) { 'open' } else { 'closed' })"
    Write-Host "Firewall rules of this test: $($own.Count)"
    if (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA $keptData)) {
        Write-Host "Your own iPads and settings: still in $keptData"
    }
    if ($registered.Count -eq 0) {
        if ($own.Count -eq 0) { Write-Host 'RESULT: the test is not installed, and it has no firewall rule.' }
        else {
            Write-Host 'RESULT: a firewall rule stayed, although the test is gone. Open "Windows Defender Firewall with Advanced'
            Write-Host "Security"" as administrator, find ""$shown"" under ""Inbound Rules"", and choose ""Disable Rule""."
        }
        return
    }

    $differences = @(foreach ($rule in $own) { Get-Differences $rule $installed (Get-ProgramText "$($rule.ApplicationName)") })
    foreach ($line in $differences) { Write-Host "  $line" }
    # Without a version both programs can be "another one", which would look alike.
    if ($own.Count -eq 1 -and $differences.Count -eq 0 -and (Get-VersionOf "$($registered[0].InstallLocation)\")) {
        Write-Host 'RESULT: exactly one rule, in the wanted form, for the installed version.'
    }
    else { Write-Host 'RESULT: not as wanted. Copy these lines into your note, quit the test and run "remove attack".' }
}

# A result of the app's test: Umbrapen puts its files into LocalCache\Umbrapen (OwnFolder.cs), but Microsoft's pages don't agree
# on what Windows does with a packaged program's files. Redirected ones would be in another folder Umbrapen, under LocalCache\Local.
function Show-WhereFilesWent($data) {
    $chosen = @($data | Where-Object {
            $place = Join-Path $_.FullName 'LocalCache\Umbrapen'
            (Test-Path -LiteralPath (Join-Path $place 'devices.dat')) -or (Test-Path -LiteralPath (Join-Path $place 'events.log'))
        })
    $any = @($data | ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Directory -Recurse -Filter 'Umbrapen' })
    Write-Host 'Please write down where the test kept its files:'
    Write-Host "  in the package's own folder: $(if ($any.Count -gt 0) { 'yes' } else { 'no' })"
    Write-Host "  exactly where Umbrapen puts them, in LocalCache\Umbrapen: $(if ($chosen.Count -gt 0) { 'yes' } else { 'no' })"
    Write-Host "  in the usual folder ($ownData): $(if (Test-Path -LiteralPath $ownData) { 'yes' } else { 'no' })"
    Write-Host ''
}

# Each test package has a name of its own, but app and attack share one. The folder tells those two apart.
function Show-OtherPackages {
    foreach ($other in 'UmbrapenPenTestPackage', 'UmbrapenPackageTest', 'UmbrapenFirewallTestPackage') {
        if ($other -eq $name) { continue }
        foreach ($one in @(Get-AppxPackage -Name $other -ErrorAction Stop)) {
            $how = switch ($other) {
                'UmbrapenPenTestPackage' { '"remove"' }
                'UmbrapenPackageTest' { if (Test-FromAttack $one) { '"remove attack"' } else { '"remove app"' } }
                default { 'firewall-test.ps1 and "remove"' }
            }
            Write-Host "STILL REGISTERED: $other. Remove it too, with $how."
        }
    }
}

function Test-FromAttack($registered) { "$($registered.InstallLocation)\" -like '*\bin\attack\*' }

function Show-WhatIsLeft([bool] $wasAttack) {
    Write-Host 'This script cannot undo what you did by hand:'
    Write-Host '  - developer mode, if you turned it on: the same switch'
    if (-not $isApp) { return }
    if ($wasAttack) {
        Write-Host 'Windows made the firewall rule with the package, so the firewall rule should be gone with it. Look:'
        Write-Host '  run this script with "look attack".'
    }
    else { Write-Host '  - the firewall rule, if you made one: scripts\firewall-remove.ps1, as administrator' }
    if (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA $keptData)) {
        Write-Host "  - the new name of your own folder: name $keptData Umbrapen again"
        # Never to be deleted: this may be the real one, if the ordinary Umbrapen ran in between.
        if (Test-Path -LiteralPath $ownData) {
            Write-Host "    A new folder $ownData is in the way, made after you renamed yours."
            Write-Host '    Rename that one to Umbrapen-from-test first. Delete nothing, and write it down.'
        }
    }
}

function Invoke-Remove {
    Assert-NotRunning
    $registered = @(Find-Registered)
    $data = @(Find-PackageData)
    if ($isApp) { Show-WhereFilesWent $data }

    Write-Host 'This will remove:'
    foreach ($one in $registered) {
        Write-Host "  the program $($one.PackageFullName), from your account"
        if (-not (Test-InFolder "$($one.InstallLocation)\" $package)) {
            Write-Host "    It was registered from another folder, which stays: $($one.InstallLocation)"
        }
    }
    foreach ($one in $data) { Write-Host "  its data: $($one.FullName)" }
    $folders = @(@($package) + @(if ($isAttack) { $switchedBuild }) | Where-Object { Test-Path -LiteralPath $_ })
    foreach ($folder in $folders) { Write-Host "  the folder $folder" }
    if ($registered.Count -eq 0 -and $data.Count -eq 0 -and $folders.Count -eq 0) { Write-Host '  nothing: there is nothing left' }
    Assert-Yes

    foreach ($one in $registered) { Remove-AppxPackage -Package $one.PackageFullName -ErrorAction Stop }
    if (@(Find-Registered).Count -gt 0) {
        Write-Host "Windows still lists the program. Restart the PC and run ""remove$again"" again."
        exit 1
    }
    # Windows removes the data by itself. This is for what it left.
    $left = $folders + @(Find-PackageData | ForEach-Object { $_.FullName }) | Where-Object { Test-Path -LiteralPath $_ }
    $stuck = @(foreach ($path in $left) {
            try { Remove-Item -LiteralPath $path -Recurse -Force -ErrorAction Stop } catch { $path }
        })
    foreach ($path in $stuck) { Write-Host "This folder is in use and still there. Restart the PC and delete it: $path" }

    Write-Host "The program is gone: $name."
    Show-OtherPackages
    Show-WhatIsLeft ($isAttack -or @($registered | Where-Object { Test-FromAttack $_ }).Count -gt 0)
    if ($stuck.Count -gt 0) { exit 1 }
}

Assert-NoLink $bin, $package
if ($isAttack) { Assert-NoLink $artifacts, $switchedBuild }
switch ($Command) {
    'prepare' { Invoke-Prepare }
    'register' { Invoke-Register }
    'look' { Invoke-Look }
    'update' { Invoke-Update }
    'remove' { Invoke-Remove }
}
