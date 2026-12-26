# Writes once a minute how much of the PC the running Umbrapen uses to a CSV file: only the time and numbers. It reads
# them and changes nothing. It waits for Umbrapen, ends with it, and prints the first, the last and the largest values.
#
# Usage: powershell -File scripts/dev/watch-usage.ps1 [-Out usage.csv] [-Hours 8] [-EverySeconds 60]
param(
  [string]$Out = (Join-Path ([IO.Path]::GetTempPath()) 'umbrapen-usage.csv'),
  [ValidateRange(0.001, 1000)][double]$Hours = 8,
  [ValidateRange(1, 3600)][int]$EverySeconds = 60
)
$ErrorActionPreference = 'Stop'

Add-Type -Namespace Umbrapen -Name Gui -MemberDefinition `
  '[DllImport("user32.dll")] public static extern uint GetGuiResources(System.IntPtr process, uint kind);'
$GdiObjects = 0 # GR_GDIOBJECTS, winuser.h
$UserObjects = 1 # GR_USEROBJECTS, winuser.h
$WaitSeconds = 5

$until = (Get-Date).AddHours($Hours)
while (-not ($process = Get-Process Umbrapen -ErrorAction SilentlyContinue | Select-Object -First 1)) {
  if ((Get-Date) -gt $until) {
    'Umbrapen was not started.'
    exit 0
  }
  Start-Sleep $WaitSeconds
}

# Kept open, so that the numbers can never be those of a later program with the same id.
$handle = $process.Handle
$columns = 'privateMB', 'workingMB', 'handles', 'threads', 'gdi', 'user', 'cpuPercent'
Set-Content $Out "time,$($columns -join ',')"
$until = (Get-Date).AddHours($Hours)
$cpu = $process.TotalProcessorTime.TotalSeconds
$at = Get-Date
$rows = @()
while ((Get-Date) -lt $until -and -not $process.WaitForExit($EverySeconds * 1000)) {
  $process.Refresh()
  $now = Get-Date
  $used = $process.TotalProcessorTime.TotalSeconds
  $row = [pscustomobject]@{
    time = $now.ToString('s')
    privateMB = [math]::Round($process.PrivateMemorySize64 / 1MB, 1)
    workingMB = [math]::Round($process.WorkingSet64 / 1MB, 1)
    handles = $process.HandleCount
    threads = $process.Threads.Count
    gdi = [Umbrapen.Gui]::GetGuiResources($handle, $GdiObjects)
    user = [Umbrapen.Gui]::GetGuiResources($handle, $UserObjects)
    # Of one processor core.
    cpuPercent = [math]::Round(100 * ($used - $cpu) / ($now - $at).TotalSeconds, 2)
  }
  # It ended while it was asked, so these numbers may be halves.
  if ($process.HasExited) { break }
  ($cpu, $at) = ($used, $now)
  $rows += $row
  # A point as the decimal mark, whatever language Windows has.
  $values = $columns | ForEach-Object { ([double]$row.$_).ToString([cultureinfo]::InvariantCulture) }
  Add-Content $Out "$($row.time),$($values -join ',')"
}

if ($rows.Count -eq 0) {
  'Umbrapen ended before the first measurement.'
  exit 0
}
"$($rows.Count) measurements, from $($rows[0].time) to $($rows[-1].time)."
$columns | ForEach-Object {
  $name = $_
  [pscustomobject]@{
    value = $name
    first = $rows[0].$name
    last = $rows[-1].$name
    largest = ($rows | Measure-Object $name -Maximum).Maximum
  }
} | Format-Table -AutoSize
