# Installs the latest Marstek Monitor on Windows. A file downloaded by PowerShell carries no "from the internet" mark,
# so SmartScreen does not ask.
#   irm https://raw.githubusercontent.com/kholodniakruslan/marstek-monitor/main/install.ps1 | iex
$ErrorActionPreference = 'Stop'
$url = 'https://github.com/kholodniakruslan/marstek-monitor/releases/latest/download/MarstekMonitor-win-Setup.exe'
$file = Join-Path $env:TEMP 'MarstekMonitor-win-Setup.exe'
Write-Host 'Завантаження Marstek Monitor...'
Invoke-WebRequest -Uri $url -OutFile $file -UseBasicParsing
Unblock-File $file
Start-Process -FilePath $file -Wait
Remove-Item $file -ErrorAction SilentlyContinue
