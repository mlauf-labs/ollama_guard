<#
.SYNOPSIS
    One-time admin setup for OllamaGuard's firewall gate.

.DESCRIPTION
    Registers two elevated scheduled tasks (OllamaGuard-Block / OllamaGuard-Unblock) that add or
    remove an inbound Windows Defender Firewall block rule on the Ollama port. OllamaGuard itself
    runs unprivileged and only triggers these tasks via `schtasks /run`, so no UAC prompt appears
    while gaming. Also ensures an inbound *allow* rule exists so that removing the block restores
    network access.

    Re-run this script after changing the port. Use -Remove to uninstall everything.

.PARAMETER Port
    The TCP port Ollama listens on. Default 11434. Must match the port in OllamaGuard settings.

.PARAMETER Remove
    Removes the scheduled tasks and firewall rules created by this script.

.EXAMPLE
    # Run from an elevated PowerShell:
    powershell -ExecutionPolicy Bypass -File scripts\setup.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\setup.ps1 -Port 11434 -Remove
#>
[CmdletBinding()]
param(
    [int]$Port = 11434,
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'

# --- Ensure we are elevated -------------------------------------------------
$identity  = [System.Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [System.Security.Principal.WindowsPrincipal]::new($identity)
if (-not $principal.IsInRole([System.Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Error 'This script must be run from an elevated (Administrator) PowerShell.'
    exit 1
}

$blockTask   = 'OllamaGuard-Block'
$unblockTask = 'OllamaGuard-Unblock'
$blockRule   = 'OllamaGuard-Block'
$allowRule   = 'OllamaGuard-Allow'

if ($Remove) {
    foreach ($t in @($blockTask, $unblockTask)) {
        schtasks /delete /tn $t /f 2>$null | Out-Null
    }
    Remove-NetFirewallRule -DisplayName $blockRule -ErrorAction SilentlyContinue
    Remove-NetFirewallRule -DisplayName $allowRule -ErrorAction SilentlyContinue
    Write-Host 'OllamaGuard firewall tasks and rules removed.' -ForegroundColor Green
    exit 0
}

# --- Inline PowerShell the tasks will run -----------------------------------
# Block: ensure exactly one inbound block rule exists for the port.
$blockCmd = @"
Remove-NetFirewallRule -DisplayName '$blockRule' -ErrorAction SilentlyContinue;
New-NetFirewallRule -DisplayName '$blockRule' -Direction Inbound -Action Block -Protocol TCP -LocalPort $Port -Profile Any | Out-Null
"@
# Unblock: drop the block rule (the allow rule below remains).
$unblockCmd = "Remove-NetFirewallRule -DisplayName '$blockRule' -ErrorAction SilentlyContinue"

function Register-GuardTask([string]$Name, [string]$Command) {
    $encoded = [Convert]::ToBase64String([System.Text.Encoding]::Unicode.GetBytes($Command))
    $action  = New-ScheduledTaskAction -Execute 'powershell.exe' `
        -Argument "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand $encoded"
    $principalObj = New-ScheduledTaskPrincipal -UserId 'NT AUTHORITY\SYSTEM' -RunLevel Highest
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
        -ExecutionTimeLimit (New-TimeSpan -Minutes 2)
    Register-ScheduledTask -TaskName $Name -Action $action -Principal $principalObj `
        -Settings $settings -Description 'Managed by OllamaGuard.' -Force | Out-Null
    Write-Host "Registered scheduled task '$Name'." -ForegroundColor Green
}

Register-GuardTask -Name $blockTask   -Command $blockCmd
Register-GuardTask -Name $unblockTask -Command $unblockCmd

# Ensure an allow rule so that removing the block returns to "reachable".
Remove-NetFirewallRule -DisplayName $allowRule -ErrorAction SilentlyContinue
New-NetFirewallRule -DisplayName $allowRule -Direction Inbound -Action Allow -Protocol TCP -LocalPort $Port -Profile Any | Out-Null
Write-Host "Ensured inbound allow rule on TCP $Port." -ForegroundColor Green

# Start unblocked.
& powershell.exe -NoProfile -Command $unblockCmd
Write-Host 'Setup complete. OllamaGuard can now gate the network without a UAC prompt.' -ForegroundColor Cyan
