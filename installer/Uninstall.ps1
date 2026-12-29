# Removes the app, its shortcut, its settings and the list of closed windows.
param([switch]$Quiet) # says nothing at the end, because nobody may be there to close the message
$ErrorActionPreference = 'SilentlyContinue'
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Unclose'
$data = Join-Path $env:APPDATA 'Unclose'

Get-Process Unclose | Where-Object { $_.Path -eq (Join-Path $dest 'Unclose.exe') } | Stop-Process -Force

Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Unclose'
Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' -Name 'Unclose'
Remove-Item (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Unclose.lnk') -Force
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Unclose' -Recurse -Force
# Windows holds on to files for a moment after the app has ended.
for ($try = 1; (Test-Path $data) -and $try -le 50; $try++) { Remove-Item $data -Recurse -Force; if (Test-Path $data) { Start-Sleep -Milliseconds 200 } }

# This script is in the folder too, so the folder goes a moment after the script has ended.
Start-Process cmd.exe -WindowStyle Hidden -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$dest`""

if ($Quiet) { return }
Add-Type -AssemblyName PresentationFramework
[System.Windows.MessageBox]::Show('Unclose has been uninstalled.', 'Unclose') | Out-Null
