<#
.SYNOPSIS
    Builds a single-file, self-contained OllamaGuard.exe (no .NET install required to run it).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'src\OllamaGuard.Windows\OllamaGuard.Windows.csproj'
$out  = Join-Path $root 'publish'

dotnet publish $proj -c $Configuration -r win-x64 --self-contained true -o $out

# The "Set up firewall" button in the app runs this script, so it must sit next to the exe.
Copy-Item (Join-Path $root 'scripts\setup.ps1') $out -Force

Write-Host "Published to $out\OllamaGuard.exe (setup.ps1 copied alongside)" -ForegroundColor Green
