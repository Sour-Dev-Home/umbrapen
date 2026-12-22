#Requires -Version 5.1
<#
.SYNOPSIS
Takes away the firewall rule that scripts/firewall-allow.ps1 added. Run as administrator.

.DESCRIPTION
Removes only the rule with the internal name "Umbrapen-Listener". Add -WhatIf to see what it would do. That needs no
administrator rights.
#>
[CmdletBinding(SupportsShouldProcess)]
param()
Set-StrictMode -Version Latest
# See firewall-allow.ps1 for why each firewall command also says -ErrorAction Stop.
$ErrorActionPreference = 'Stop'

$user = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $user.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -and -not $WhatIfPreference) {
    throw 'Please run this in a PowerShell window that was opened with "Run as administrator".'
}

function Find-UmbrapenRule { @(Get-NetFirewallRule -ErrorAction Stop | Where-Object Name -eq 'Umbrapen-Listener') }

$rules = @(Find-UmbrapenRule)
if ($rules.Count -eq 0) {
    Write-Host 'There is no Umbrapen rule to remove.'
    return
}

if ($PSCmdlet.ShouldProcess('Windows Firewall', 'remove the rule "Umbrapen (iPad connection)"')) {
    $rules | Remove-NetFirewallRule -ErrorAction Stop
    if (@(Find-UmbrapenRule).Count -gt 0) { throw 'The Umbrapen rule is still there.' }
    Write-Host 'Done: the Umbrapen rule is gone.'
}
