# EdgeSlide installer for Windows: downloads the latest release to %LOCALAPPDATA%\EdgeSlide and starts it.
$ErrorActionPreference = 'Stop'

$url = 'https://github.com/Ashishraj312/Edgeslide-by-Ashish/releases/latest/download/EdgeSlide-Windows.zip'
$dir = Join-Path $env:LOCALAPPDATA 'EdgeSlide'
$zip = Join-Path $env:TEMP 'EdgeSlide-Windows.zip'

Write-Host 'Downloading EdgeSlide...'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing

Write-Host 'Installing...'
Get-Process -Name EdgeSlide -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
New-Item -ItemType Directory -Force -Path $dir | Out-Null
Expand-Archive -Path $zip -DestinationPath $dir -Force
Remove-Item $zip -Force
Unblock-File -Path (Join-Path $dir 'EdgeSlide.exe')

# Start-menu shortcut
$lnk = Join-Path ([Environment]::GetFolderPath('Programs')) 'EdgeSlide.lnk'
$shell = New-Object -ComObject WScript.Shell
$sc = $shell.CreateShortcut($lnk)
$sc.TargetPath = Join-Path $dir 'EdgeSlide.exe'
$sc.WorkingDirectory = $dir
$sc.Save()

Start-Process (Join-Path $dir 'EdgeSlide.exe')
Write-Host 'Done. Look for the EdgeSlide icon in the system tray (bottom-right, click the ^ arrow if you do not see it).'
