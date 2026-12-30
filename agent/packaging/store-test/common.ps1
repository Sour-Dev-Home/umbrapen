# What package-test.ps1 and firewall-test.ps1 share. It does nothing by itself.

$port = '47810' # agent/src/App/ConnectionParts.cs, and every manifest here that has a firewall rule.

function Stop-Here([string] $why) {
    Write-Host $why
    Write-Host 'Nothing was changed.'
    exit 1
}

# Through a link, deleting the package's folder would empty a folder somewhere else.
function Assert-NoLink([string[]] $folders) {
    foreach ($folder in $folders) {
        if (-not (Test-Path -LiteralPath $folder)) { continue }
        $attributes = (Get-Item -LiteralPath $folder -Force).Attributes
        if ($attributes -band [IO.FileAttributes]::ReparsePoint) {
            Stop-Here "This folder is a link to another place, so this script doesn't touch it. Remove the link first: $folder"
        }
    }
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

function Test-InFolder([string] $path, [string] $folder) {
    [Environment]::ExpandEnvironmentVariables($path).StartsWith("$folder\", [StringComparison]::OrdinalIgnoreCase)
}

# What a rule says about itself, without its values: is it about the package with this name?
function Test-Mention([object[]] $words, [string] $identity, [string] $shownName) {
    foreach ($word in $words) {
        if ("$word".IndexOf($identity, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return $true }
        if ("$word" -eq $shownName) { return $true }
    }
    return $false
}

# The list that Umbrapen reads (agent/src/Platform/Firewall.cs), so this sees what Umbrapen would see.
function Read-Rules([string] $folder, [string] $identity, [string] $shownName) {
    try {
        $policy = New-Object -ComObject HNetCfg.FwPolicy2 -ErrorAction Stop
        $all = @($policy.Rules)
    }
    catch { $all = @() }
    # A PC always has rules. An empty list would look like "no rule".
    if ($all.Count -eq 0) { throw 'no rules' }
    $own = @($all | Where-Object {
            (Test-InFolder "$($_.ApplicationName)" $folder) -or
            (Test-Mention ($_.Name, $_.Description, $_.Grouping, $_.ApplicationName, $_.LocalAppPackageId) $identity $shownName)
        })
    return @{ Total = $all.Count; Own = $own }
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

# The wanted form is rule F2 of docs/own-network-check.md. The values are those of icftypes.h. The two programs are words for
# the reader, never a path.
function Get-Differences($rule, [string] $wantedProgram, [string] $foundProgram) {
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
        @('program', $wantedProgram, $foundProgram)
    )
    foreach ($field in $fields) {
        if ($field[1] -ne $field[2]) { "$($field[0]): wanted $($field[1]), found $($field[2])" }
    }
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

# The three pictures that every manifest here names.
function Save-Logos([string] $package) {
    $logos = Join-Path $package 'logos'
    New-Item -ItemType Directory -Path $logos | Out-Null
    Add-Type -AssemblyName System.Drawing
    Save-Logo (Join-Path $logos 'store.png') 50
    Save-Logo (Join-Path $logos 'small.png') 44
    Save-Logo (Join-Path $logos 'tile.png') 150
}
