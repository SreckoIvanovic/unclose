# The way of somebody who downloaded the source: installs the app, follows its first lesson, lets it start with Windows, installs it
# again while it runs, and removes everything. Only for the computers that GitHub tests on, because it is about the installed copy
# and its real settings.
param([string]$Pictures) # a folder for pictures of the screen
if (-not $env:CI) { throw 'This would replace the installed app and delete its settings.' }
. "$PSScriptRoot/checks.ps1"
$root = Split-Path $PSScriptRoot
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Unclose'
$exe = Join-Path $dest 'Unclose.exe'
$data = Join-Path $env:APPDATA 'Unclose'
$shortcut = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Unclose.lnk'
$windows = 'HKCU:\Software\Microsoft\Windows\CurrentVersion'

function Install { cmd.exe /c "$root\Install.cmd < nul" } # it waits for a key at the end
function Get-Installed { Get-Process Unclose -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } }
function Get-Value([string]$Key, [string]$Name) { (Get-ItemProperty "$windows\$Key" -ErrorAction SilentlyContinue).$Name }

Assert (-not (Test-Path $dest) -and -not (Test-Path $data)) 'It is installed already.'
'--- from scratch'
Install
Wait-Until { Get-Installed } 30 'The installed app does not run.'
$app = Get-Installed
$window = Wait-Window $app 'Unclose'
Save-Screen 'installed'
"Installed apps: $(Get-Value 'Uninstall\Unclose' 'DisplayName') $(Get-Value 'Uninstall\Unclose' 'DisplayVersion'), $([int]((Get-Value 'Uninstall\Unclose' 'EstimatedSize') / 1KB)) MB"
$target = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut).TargetPath
Assert ($target -eq $exe) "The shortcut leads to '$target'."

'--- the first lesson: close it, press the shortcut'
Close-Window $window
Wait-Until { -not (Find-Window 'Unclose') } 10 'The window does not close.'
Send-Shortcut
$window = Wait-Window $app 'Unclose'
Save-Screen 'installed-lesson'
(Find-Part $window 'Start with Windows')[0].GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle()
Wait-Until { (Get-Value 'Run' 'Unclose') -eq "`"$exe`"" } 10 'It will not start with Windows.'
(Find-Part $window 'Done')[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()

'--- a program'
$map = Open-Window 'charmap.exe' 'Character Map'
Close-Window $map
Wait-Log 'kept' 10
Send-Shortcut
Wait-Until { Find-Window 'Character Map' } 20 'It did not come back.'
Start-Sleep 1
Save-Screen 'installed-reopened'
Get-Process charmap | Stop-Process

'--- the next time somebody signs in'
Stop-Process -Id $app.Id -Force; $app.WaitForExit()
$app = Start-Process (Get-Value 'Run' 'Unclose').Trim('"') -PassThru
Start-Sleep 4
Assert (-not $app.HasExited) 'It ended right away.'
Assert ($app.MainWindowHandle -eq [IntPtr]::Zero) 'It opened a window by itself.'

'--- from the Start menu, while it runs'
Start-Process $shortcut
$window = Wait-Window $app 'Unclose settings'
$switch = (Find-Part $window 'Start with Windows')[0].GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
Assert ($switch.Current.ToggleState -eq 'On') 'The settings do not know that it starts with Windows.'
(Find-Part $window 'Theme: Reel')[0].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
Wait-Until { (Get-Content (Join-Path $data 'settings.json') -Raw) -match '"Reel"' } 10 'The theme was not kept.'
Save-Screen 'installed-settings'
Assert (@(Get-Installed).Count -eq 1) 'There are two of them.'

'--- a newer one, while it runs'
$before = (Get-FileHash (Join-Path $data 'settings.json')).Hash
Install
Wait-Until { Get-Installed | Where-Object Id -ne $app.Id } 30 'The newer one does not run.'
Assert $app.HasExited 'The old one still runs.'
Start-Sleep 4
$app = Get-Installed
Assert (@($app).Count -eq 1 -and $app.MainWindowHandle -eq [IntPtr]::Zero) 'The newer one starts as if it had never been there.'
Assert ((Get-FileHash (Join-Path $data 'settings.json')).Hash -eq $before) 'The settings have changed.'
Assert ((Get-Value 'Run' 'Unclose') -eq "`"$exe`"") 'It no longer starts with Windows.'
'--- the log'
Show-Log

'--- removing it, with nobody there'
$removing = Start-Process cmd.exe -ArgumentList "/c $(Get-Value 'Uninstall\Unclose' 'QuietUninstallString')" -PassThru
Assert ($removing.WaitForExit(60000)) 'It waits for somebody.'
Wait-Until { -not (Test-Path $dest) } 30 'The app is still there.'
Assert $app.HasExited 'The app still runs.'
foreach ($what in $data, $shortcut, "$windows\Uninstall\Unclose") { Assert (-not (Test-Path $what)) "$what is still there." }
Assert ($null -eq (Get-Value 'Run' 'Unclose')) 'It still starts with Windows.'
'Nothing is left.'
