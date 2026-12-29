# Builds Unclose and installs it for the current user. No administrator rights needed.
$ErrorActionPreference = 'Stop'
$root    = Split-Path $PSScriptRoot -Parent
$publish = Join-Path $root 'publish'
$dest    = Join-Path $env:LOCALAPPDATA 'Programs\Unclose'
$exe     = Join-Path $dest 'Unclose.exe'
$startMenuLnk = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Unclose.lnk'
$uninstKey    = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Unclose'

$sdks = if (Get-Command dotnet -ErrorAction SilentlyContinue) { & dotnet --list-sdks }
if (-not ($sdks | Where-Object { $_ -match '^(\d+)\.' -and [int]$Matches[1] -ge 10 })) {
    Write-Host 'Unclose is built on this computer, and that takes the .NET 10 SDK:' -ForegroundColor Yellow
    Write-Host 'https://dotnet.microsoft.com/download' -ForegroundColor Yellow
    Write-Host 'Install it and start this again.' -ForegroundColor Yellow
    exit 1
}

Write-Host "Building Unclose..." -ForegroundColor Cyan
& dotnet publish (Join-Path $root 'src\Unclose\Unclose.csproj') -c Release -r win-x64 -o $publish --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

# Only the installed copy; one that was started from the source folder is left alone.
Get-Process Unclose -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force

Write-Host "Installing to $dest" -ForegroundColor Cyan
New-Item -ItemType Directory -Force $dest | Out-Null
# Windows holds on to the file for a moment after the old copy has ended.
for ($try = 1; ; $try++) {
    try { Copy-Item (Join-Path $publish 'Unclose.exe') $dest -Force; break }
    catch { if ($try -eq 50) { throw }; Start-Sleep -Milliseconds 200 }
}
Copy-Item (Join-Path $PSScriptRoot 'Uninstall.ps1') $dest -Force

$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut($startMenuLnk)
$lnk.TargetPath = $exe
$lnk.WorkingDirectory = $dest
$lnk.IconLocation = "$exe,0"
$lnk.Description = 'Ctrl+Shift+T for all of Windows'
$lnk.Save()

$version = (Get-Item $exe).VersionInfo.ProductVersion -replace '\+.*$', ''
$sizeKb  = [int]((Get-ChildItem $dest -File | Measure-Object Length -Sum).Sum / 1KB)
$uninstallCmd = "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$dest\Uninstall.ps1`""
New-Item -Path $uninstKey -Force | Out-Null
$props = @{
    DisplayName          = 'Unclose'
    DisplayVersion       = $version
    Publisher            = 'Srecko Ivanovic'
    DisplayIcon          = "$exe,0"
    InstallLocation      = $dest
    UninstallString      = $uninstallCmd
    QuietUninstallString = "$uninstallCmd -Quiet"
    InstallDate          = (Get-Date -Format 'yyyyMMdd')
}
foreach ($k in $props.Keys) { Set-ItemProperty -Path $uninstKey -Name $k -Value $props[$k] }
Set-ItemProperty -Path $uninstKey -Name NoModify -Value 1 -Type DWord
Set-ItemProperty -Path $uninstKey -Name NoRepair -Value 1 -Type DWord
Set-ItemProperty -Path $uninstKey -Name EstimatedSize -Value $sizeKb -Type DWord

# Through Explorer, so that it doesn't end together with this window.
Start-Process explorer.exe -ArgumentList "`"$exe`""

Write-Host ""
Write-Host "Unclose $version installed." -ForegroundColor Green
Write-Host "Look for the small green sign next to the clock. Uninstall from Settings > Apps > Installed apps."
