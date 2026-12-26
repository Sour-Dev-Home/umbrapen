# What package-test.ps1 and firewall-test.ps1 share. It does nothing by itself.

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
