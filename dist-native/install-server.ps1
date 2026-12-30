<#
.SYNOPSIS
    Installs or updates the NewERA POS server on the host PC. Run in PowerShell as Administrator.

.EXAMPLE
    .\install-server.ps1 -HostData "C:\NewERA POS" -SecondData "E:\till2-copy"
    First installation: imports the old menu and orders of both tills, then starts the server.

.EXAMPLE
    .\install-server.ps1
    Updates an installed server to the NewERA-POS-Server.exe beside this script.
#>
#Requires -RunAsAdministrator
param(
    # The old POS folder on this PC (it holds menu.json and orders). Imported once.
    [string]$HostData,
    # A copy of the old POS folder from the other till.
    [string]$SecondData,
    [int]$Port = 5080
)

$ErrorActionPreference = 'Stop'
$service = 'NewERAPOSServer'
$title = 'NewERA POS Server'
$install = Join-Path $env:ProgramFiles $title
$data = Join-Path $env:ProgramData 'NewERA POS'
$exe = Join-Path $install 'NewERA-POS-Server.exe'
$source = Join-Path $PSScriptRoot 'NewERA-POS-Server.exe'
if (-not (Test-Path -LiteralPath $source)) { throw "NewERA-POS-Server.exe must be in the same folder as this script." }
if ($SecondData -and -not $HostData) { throw "-SecondData also needs -HostData." }

# A path ending in "\" would otherwise swallow the closing quote when passed to the program.
function Get-Folder([string]$path) {
    $full = (Resolve-Path -LiteralPath $path).ProviderPath
    if ($full.EndsWith('\')) { "$full." } else { $full }
}
$folders = @()
if ($HostData) { $folders += Get-Folder $HostData }
if ($SecondData) { $folders += Get-Folder $SecondData }

$existing = Get-Service -Name $service -ErrorAction SilentlyContinue
if ($existing) { Stop-Service -Name $service }

New-Item -ItemType Directory -Force -Path $install, $data | Out-Null
Copy-Item -LiteralPath $source -Destination $exe -Force
# The service runs as the low-privilege "Local Service" account, which needs to write the database.
icacls $data /grant '*S-1-5-19:(OI)(CI)M' | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Could not set permissions on $data" }

if ($folders.Count -gt 0) {
    & $exe import @folders
    if ($LASTEXITCODE -ne 0) {
        # An already installed server carries on as before.
        if ($existing) { Start-Service -Name $service }
        throw "The import failed; nothing was imported. Fix the problem above and run this again."
    }
}

$command = "`"$exe`" --urls http://*:$Port"
if ($existing) {
    Set-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$service" -Name ImagePath -Value $command
}
else {
    New-Service -Name $service -BinaryPathName $command -DisplayName $title -StartupType Automatic `
        -Description 'Holds the menu and orders shared by the NewERA POS tills.' | Out-Null
}
sc.exe config $service obj= 'NT AUTHORITY\LocalService' | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Could not set the service account." }
sc.exe failure $service reset= 86400 actions= restart/5000/restart/5000/restart/60000 | Out-Null

# Only this local network, and only while Windows treats it as Private.
Get-NetFirewallRule -DisplayName $title -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -DisplayName $title -Direction Inbound -Action Allow -Protocol TCP -LocalPort $Port `
    -Program $exe -Profile Private -RemoteAddress LocalSubnet | Out-Null

Start-Service -Name $service
Start-Sleep -Seconds 3
Invoke-RestMethod -Uri "http://localhost:$Port/api/sync" -TimeoutSec 15 | Out-Null
Write-Host "The server is running and starts by itself when this PC boots." -ForegroundColor Green

Write-Host "`nThis PC's addresses (give the other till the fixed one):"
Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notmatch '^(127\.|169\.254\.)' } |
    ForEach-Object { Write-Host "  $($_.IPAddress)  ($($_.InterfaceAlias))" }
Get-NetConnectionProfile | Where-Object NetworkCategory -eq 'Public' | ForEach-Object {
    Write-Warning "The network '$($_.Name)' is set to Public, so the other till cannot connect. Change it to Private in Settings > Network & internet."
}
