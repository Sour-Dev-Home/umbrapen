#Requires -Version 5.1
#Requires -PSEdition Desktop
<#
.SYNOPSIS
Runs a development build as a Windows package, to see whether the pen still works (docs/store-package-test.md).

.DESCRIPTION
  prepare   builds the package into a git-ignored folder under bin, beside this script
  register  tells Windows about that folder, for your account only
  remove    takes it away again, with its data and the folder

There are two packages, and each command is about one of them:
  pen       the small test, and what you get without a second word: the pen test tool alone, as the command
            umbrapen-pen-test. It needs no iPad and no firewall rule
  app       the later step: all of Umbrapen, in the Start menu

register and remove say what they will do and wait for a typed yes. None of the three needs administrator rights, adds a
certificate, or changes the firewall or developer mode. It never starts or stops a program of the test.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 prepare

.EXAMPLE
powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 prepare app
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)] [ValidateSet('prepare', 'register', 'remove')] [string] $Command,
    [Parameter(Position = 1)] [ValidateSet('pen', 'app')] [string] $Which = 'pen'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$isApp = $Which -eq 'app'
if ($isApp) {
    $name = 'UmbrapenPackageTest' # The Identity in app\AppxManifest.xml.
    $project = 'src\App\Umbrapen.App.csproj'
    $process = 'Umbrapen'
    $needed = 'Umbrapen.exe', 'page\index.html'
    $again = ' app' # What to type after a command of this script.
}
else {
    $name = 'UmbrapenPenTestPackage' # The Identity in pen\AppxManifest.xml.
    $project = 'tools\PenTest\Umbrapen.PenTest.csproj'
    $process = 'PenTest'
    $needed = @('PenTest.exe')
    $again = ''
}
$bin = Join-Path $PSScriptRoot 'bin'
$package = Join-Path $bin $Which
$manifest = Join-Path $package 'AppxManifest.xml'
$packagesData = Join-Path $env:LOCALAPPDATA 'Packages'
$ownData = Join-Path $env:LOCALAPPDATA 'Umbrapen' # App.xaml.cs, Folder
$keptData = 'Umbrapen-before-test'

function Stop-Here([string] $why) {
    Write-Host $why
    Write-Host 'Nothing was changed.'
    exit 1
}

# Through a link, deleting the package's folder would empty a folder somewhere else.
function Assert-NoLink {
    foreach ($folder in $bin, $package) {
        if (-not (Test-Path -LiteralPath $folder)) { continue }
        $attributes = (Get-Item -LiteralPath $folder -Force).Attributes
        if ($attributes -band [IO.FileAttributes]::ReparsePoint) {
            Stop-Here "This folder is a link to another place, so this script doesn't touch it. Remove the link first: $folder"
        }
    }
}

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

function Assert-Yes {
    $answer = Read-Host 'Type yes to go on'
    if ("$answer".Trim() -ne 'yes') { Stop-Here 'That was not a yes.' }
}

function Test-DeveloperMode {
    $key = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock'
    $values = Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
    if ($null -eq $values) { return $false }
    $value = $values.PSObject.Properties['AllowDevelopmentWithoutDevLicense']
    return $null -ne $value -and $value.Value -eq 1
}

# The same nib as the tray icon (TrayIcon.cs), on orange, so that nobody takes it for the real one.
function Save-Logo([string] $path, [int] $size) {
    $picture = New-Object System.Drawing.Bitmap $size, $size
    $canvas = [System.Drawing.Graphics]::FromImage($picture)
    try {
        $canvas.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $canvas.ScaleTransform($size / 32, $size / 32)
        $canvas.FillEllipse([System.Drawing.Brushes]::DarkOrange, 0, 0, 31, 31)
        $nib = [System.Drawing.Point[]] @('8,24', '11,15', '20,6', '26,12', '17,21' | ForEach-Object {
                $x, $y = $_.Split(',')
                New-Object System.Drawing.Point ([int] $x), ([int] $y)
            })
        $canvas.FillPolygon([System.Drawing.Brushes]::White, $nib)
        $picture.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $canvas.Dispose()
        $picture.Dispose()
    }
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
    & dotnet publish $project -c Debug -o $package -p:RestoreLockedMode=true -m:4 -nodeReuse:false
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'The build failed, so there is no package. See the messages above.'
        exit 1
    }

    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "$Which\AppxManifest.xml") -Destination $manifest
    $logos = Join-Path $package 'logos'
    New-Item -ItemType Directory -Path $logos | Out-Null
    Add-Type -AssemblyName System.Drawing
    Save-Logo (Join-Path $logos 'store.png') 50
    Save-Logo (Join-Path $logos 'small.png') 44
    Save-Logo (Join-Path $logos 'tile.png') 150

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
    if ($isApp) { Write-Host 'It will be in the Start menu, as "Umbrapen package test".' }
    else { Write-Host 'You can then type the command umbrapen-pen-test in a terminal. Nothing is added to the Start menu.' }
    Write-Host "It is not started. Do not move or delete the folder until you ran ""remove$again""."
    Assert-Yes
    Add-AppxPackage -Register $manifest -ErrorAction Stop
    if (@(Find-Registered).Count -eq 0) {
        Write-Host "Windows gave no error, but does not list the package. Run ""remove$again"", and write this down."
        exit 1
    }
    if ($isApp) {
        Write-Host 'Done. Start "Umbrapen package test" from the Start menu, not from the folder.'
        Write-Host "Do not give $keptData its old name back before you ran ""remove app"": the test would change your own files."
    }
    else { Write-Host 'Done. Type: umbrapen-pen-test self' }
}

# A result of the app's test: Microsoft's pages don't agree on where a packaged program's files go.
function Show-WhereFilesWent($data) {
    $private = @($data | ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Directory -Recurse -Filter 'Umbrapen' })
    Write-Host 'Please write down where the test kept its files:'
    Write-Host "  in the package's own folder: $(if ($private.Count -gt 0) { 'yes' } else { 'no' })"
    Write-Host "  in the usual folder ($ownData): $(if (Test-Path -LiteralPath $ownData) { 'yes' } else { 'no' })"
    Write-Host ''
}

function Show-WhatIsLeft {
    Write-Host 'This script cannot undo what you did by hand:'
    Write-Host '  - developer mode, if you turned it on: the same switch'
    if (-not $isApp) { return }
    Write-Host '  - the firewall rule, if you made one: scripts\firewall-remove.ps1, as administrator'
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
    if (Test-Path -LiteralPath $package) { Write-Host "  the folder $package" }
    if ($registered.Count -eq 0 -and $data.Count -eq 0 -and -not (Test-Path -LiteralPath $package)) { Write-Host '  nothing: there is nothing left' }
    Assert-Yes

    foreach ($one in $registered) { Remove-AppxPackage -Package $one.PackageFullName -ErrorAction Stop }
    if (@(Find-Registered).Count -gt 0) {
        Write-Host "Windows still lists the program. Restart the PC and run ""remove$again"" again."
        exit 1
    }
    # Windows removes the data by itself. This is for what it left.
    $left = @($package) + @(Find-PackageData | ForEach-Object { $_.FullName }) | Where-Object { Test-Path -LiteralPath $_ }
    $stuck = @(foreach ($path in $left) {
            try { Remove-Item -LiteralPath $path -Recurse -Force -ErrorAction Stop } catch { $path }
        })
    foreach ($path in $stuck) { Write-Host "This folder is in use and still there. Restart the PC and delete it: $path" }

    Write-Host 'The program is gone.'
    Show-WhatIsLeft
    if ($stuck.Count -gt 0) { exit 1 }
}

Assert-NoLink
switch ($Command) {
    'prepare' { Invoke-Prepare }
    'register' { Invoke-Register }
    'remove' { Invoke-Remove }
}
