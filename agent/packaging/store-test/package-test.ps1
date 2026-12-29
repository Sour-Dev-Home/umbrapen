#Requires -Version 5.1
#Requires -PSEdition Desktop
<#
.SYNOPSIS
Runs a development build as a Windows package, to see whether the pen still works (docs/store-package-test.md).

.DESCRIPTION
  prepare   builds the package into a git-ignored folder under bin, beside this script
  register  tells Windows about that folder, for your account only
  remove    takes it away again, with its data and the folder

There are three packages, and each command is about one of them:
  pen       the small test, and what you get without a second word: the pen test tool alone, as the command
            umbrapen-pen-test. It needs no iPad and no firewall rule
  app       the later step: all of Umbrapen, in the Start menu
  attack    only for the attack test (docs/own-network-check.md): all of Umbrapen, built with the switch that takes a
            firewall rule for any sender. Windows makes that rule from the package. It has the same name as app, so only
            one of the two can be registered

register and remove say what they will do and wait for a typed yes. None of the three needs administrator rights, adds a
certificate, or changes the firewall or developer mode itself. It never starts or stops a program of the test.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 prepare

.EXAMPLE
powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 prepare app
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)] [ValidateSet('prepare', 'register', 'remove')] [string] $Command,
    [Parameter(Position = 1)] [ValidateSet('pen', 'app', 'attack')] [string] $Which = 'pen'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$isAttack = $Which -eq 'attack'
$isApp = $isAttack -or $Which -eq 'app' # All of Umbrapen, and not the small test.
# Always said, because MSBuild takes variables of the window too. With it, the build has a folder of its own
# (agent\Directory.Build.props), and no other package may get the switch.
$switchOption = "-p:UmbrapenAttackTest=$(if ($isAttack) { 'true' } else { 'false' })"
$shown = if ($isAttack) { 'Umbrapen attack test' } else { 'Umbrapen package test' }
if ($isApp) {
    $name = 'UmbrapenPackageTest' # The Identity in app\AppxManifest.xml and attack\AppxManifest.xml.
    $project = 'src\App\Umbrapen.App.csproj'
    $process = 'Umbrapen'
    $needed = 'Umbrapen.exe', 'page\index.html'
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
$manifest = Join-Path $package 'AppxManifest.xml'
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

function Assert-NotRunning {
    if (@(Get-Process -Name $process -ErrorAction SilentlyContinue).Count -eq 0) { return }
    if ($isApp) { Stop-Here 'Umbrapen is running. Quit it first: right-click its icon near the clock and choose "Quit".' }
    Stop-Here 'The pen test is running. Wait until it is done, or press Ctrl+C in its window.'
}

function Invoke-Prepare {
    if (@(Find-Registered).Count -gt 0) {
        Stop-Here "Windows still uses the last package of this test. Run this script with ""remove$again"" first."
    }
    $root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).ProviderPath
    if ($isApp -and -not (Test-Path -LiteralPath (Join-Path $root 'web\dist\index.html'))) {
        Stop-Here 'The page for the iPad is missing. Build it first: "pnpm build" in the folder web.'
    }
    if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package -Recurse -Force }

    # From agent\, where global.json pins the SDK. Locked, so that no packages.lock.json changes.
    Set-Location -LiteralPath (Join-Path $root 'agent')
    & dotnet publish $project -c Debug -o $package -p:RestoreLockedMode=true -m:4 -nodeReuse:false $switchOption
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'The build failed, so there is no package. See the messages above.'
        exit 1
    }

    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "$Which\AppxManifest.xml") -Destination $manifest
    Save-Logos $package

    foreach ($file in $needed) {
        if (-not (Test-Path -LiteralPath (Join-Path $package $file))) {
            Write-Host "The package isn't complete: $file is missing."
            exit 1
        }
    }
    Write-Host "Ready: $package"
    Write-Host "Windows does not know it yet. The next step is ""register$again""."
}

function Invoke-Register {
    foreach ($file in @('AppxManifest.xml', 'logos\tile.png') + $needed) {
        if (-not (Test-Path -LiteralPath (Join-Path $package $file))) {
            Stop-Here "There is no complete package yet. Run this script with ""prepare$again"" first."
        }
    }
    # The manifest says what Windows grants, so it must be the one that was reviewed.
    $committed = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "$Which\AppxManifest.xml"))
    if ([IO.File]::ReadAllText($manifest) -cne $committed) {
        Stop-Here "The package's manifest isn't the one in this repository. Run this script with ""prepare$again"" again."
    }
    if (-not (Test-DeveloperMode)) {
        Stop-Here ('Developer mode is off, and Windows only takes a package from a folder when it is on. This script does not ' +
            'turn it on. docs/store-package-test.md says where the switch is and what it changes.')
    }
    if (@(Find-Registered).Count -gt 0) { Stop-Here 'It is registered already.' }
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

    Write-Host 'This will tell Windows, for your account only, about the program in this folder:'
    Write-Host "  $package"
    if ($isApp) { Write-Host "It will be in the Start menu, as ""$shown""." }
    else { Write-Host 'You can then type the command umbrapen-pen-test in a terminal. Nothing is added to the Start menu.' }
    if ($isAttack) {
        Write-Host 'Windows will add one firewall rule for this program: TCP port 47810, on private networks, from any sender.'
        Write-Host 'So only Umbrapen itself keeps other networks out while it shows a code or waits for an iPad.'
    }
    Write-Host "It is not started. Do not move or delete the folder until you ran ""remove$again""."
    Assert-Yes
    Add-AppxPackage -Register $manifest -ErrorAction Stop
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

function Test-FromAttack($registered) { "$($registered.InstallLocation)".TrimEnd('\') -like '*\attack' }

function Show-WhatIsLeft([bool] $wasAttack) {
    Write-Host 'This script cannot undo what you did by hand:'
    Write-Host '  - developer mode, if you turned it on: the same switch'
    if (-not $isApp) { return }
    if ($wasAttack) {
        Write-Host 'Windows made the firewall rule with the package, so the firewall rule should be gone with it. Look:'
        Write-Host '  docs/own-network-check.md, "The attack test''s package", says how.'
    }
    else { Write-Host '  - the firewall rule, if you made one: scripts\firewall-remove.ps1, as administrator' }
    if (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA $keptData)) {
        Write-Host "  - the new name of your own folder: name $keptData Umbrapen again"
        # Never "delete it" alone: this may be the real one, if the ordinary Umbrapen ran in between.
        if (Test-Path -LiteralPath $ownData) {
            Write-Host "    First look at $ownData, which was made after you renamed yours."
            Write-Host '    It is from the test, unless you started your ordinary Umbrapen since. If it is, delete it.'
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
        if ("$($one.InstallLocation)".TrimEnd('\') -ne $package) {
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
    'remove' { Invoke-Remove }
}
