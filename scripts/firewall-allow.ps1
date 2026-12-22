#Requires -Version 5.1
<#
.SYNOPSIS
Lets devices on your own network reach Umbrapen (ADR 0012). Run once, as administrator.

.DESCRIPTION
Adds one rule to Windows Firewall, named "Umbrapen (iPad connection)". It allows incoming connections only:
  - to the one program you name,
  - on one TCP port,
  - on networks that Windows marks as private,
  - from devices on the same network.
It changes nothing else, and stops when Windows already has another rule for the program.
scripts/firewall-remove.ps1 takes the rule away again. Do that when you stop developing: the rule trusts the program's
path, and any program you run could replace a file in a build folder.
Add -WhatIf to see what it would do. That needs no administrator rights.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File scripts\firewall-allow.ps1 -Program <path to Umbrapen.exe>
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)] [string] $Program,
    # The agent listens on the same number.
    [ValidateRange(1024, 49151)] [int] $Port = 47810
)
Set-StrictMode -Version Latest
# The firewall's commands don't follow this setting when the script is started from an open window, so each of them
# also says -ErrorAction Stop.
$ErrorActionPreference = 'Stop'

$ruleName = 'Umbrapen-Listener'
$path = (Resolve-Path -LiteralPath $Program).ProviderPath
if ((Split-Path $path -Leaf) -ne 'Umbrapen.exe') { throw "This isn't Umbrapen.exe: $path" }

$user = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $user.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -and -not $WhatIfPreference) {
    throw 'Please run this in a PowerShell window that was opened with "Run as administrator".'
}

# A block rule would win over ours, and another allow rule could let more in. Windows makes both kinds when its own
# question about the program is answered. ActiveStore holds the rules in force, those of a policy too.
$others = @(Get-NetFirewallApplicationFilter -PolicyStore ActiveStore -ErrorAction Stop |
    Where-Object { [Environment]::ExpandEnvironmentVariables($_.Program) -eq $path } |
    Get-NetFirewallRule -ErrorAction Stop |
    Where-Object { $_.Name -ne $ruleName -and $_.Direction -eq 'Inbound' -and $_.Enabled -eq 'True' })
if ($others.Count -gt 0) {
    $others | Format-Table DisplayName, Action, Profile, Name -AutoSize | Out-String | Write-Host
    throw 'Windows already has the rules above for this program. Nothing was changed.'
}

$what = "allow TCP port $Port, on private networks, from the local subnet, to $path"
if (-not $PSCmdlet.ShouldProcess('Windows Firewall', $what)) { return }

# So that running it again, or for a new location, leaves one rule.
Get-NetFirewallRule -ErrorAction Stop | Where-Object Name -eq $ruleName | Remove-NetFirewallRule -ErrorAction Stop
$rule = @{
    Name          = $ruleName
    DisplayName   = 'Umbrapen (iPad connection)'
    Description   = 'Lets an iPad on your own network connect to Umbrapen.'
    Direction     = 'Inbound'
    Action        = 'Allow'
    Program       = $path
    Protocol      = 'TCP'
    LocalPort     = $Port
    Profile       = 'Private'
    RemoteAddress = 'LocalSubnet'
}
New-NetFirewallRule @rule -ErrorAction Stop | Out-Null

# What is in force now, not what was asked for: a policy can make Windows ignore rules like this one.
$made = Get-NetFirewallRule -PolicyStore ActiveStore -ErrorAction Stop | Where-Object Name -eq $ruleName
if ($null -eq $made) {
    Get-NetFirewallRule -Name $ruleName -ErrorAction Stop | Remove-NetFirewallRule -ErrorAction Stop
    throw "Windows doesn't apply the rule, perhaps because of a policy, so it was removed again."
}
$ports = $made | Get-NetFirewallPortFilter -ErrorAction Stop
$from = ($made | Get-NetFirewallAddressFilter -ErrorAction Stop).RemoteAddress
$for = ($made | Get-NetFirewallApplicationFilter -ErrorAction Stop).Program
$isRight = $made.Enabled -eq 'True' -and $made.Action -eq 'Allow' -and $made.Direction -eq 'Inbound' -and
    $made.Profile -eq 'Private' -and $ports.Protocol -eq 'TCP' -and "$($ports.LocalPort)" -eq "$Port" -and
    "$from" -eq 'LocalSubnet' -and $for -eq $path
if (-not $isRight) {
    Get-NetFirewallRule -Name $ruleName -ErrorAction Stop | Remove-NetFirewallRule -ErrorAction Stop
    throw "Windows didn't store the rule as asked, so it was removed again."
}
Write-Host "Done: $what"
