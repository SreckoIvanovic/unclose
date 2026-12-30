# Installs programs that many people have and tries each with the finished app: open it, close it, bring it back.
# See "popular" in tests/Unclose.LiveTests. By hand, from .github/workflows/programs.yml.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Group, [string]$Pictures)
if (-not $env:CI) { throw 'This is for the computers that GitHub tests on: it installs programs and closes them all.' }
$ErrorActionPreference = 'Stop'

# name | Chocolatey package | where it is, or else its name in the Start menu | file to open with it | title of the main window, if questions come first ("~": if it is slow)
$programs = @{
    Tools = @'
Notepad++ | notepadplusplus | C:\Program Files\Notepad++\notepad++.exe | note.txt
VS Code | vscode | C:\Program Files\Microsoft VS Code\Code.exe | note.txt
Sublime Text | sublimetext4 | C:\Program Files\Sublime Text\sublime_text.exe | note.txt
7-Zip | 7zip | C:\Program Files\7-Zip\7zFM.exe | things.zip
WinRAR | winrar | C:\Program Files\WinRAR\WinRAR.exe | things.zip
Everything | everything | C:\Program Files\Everything\Everything.exe |
PuTTY | putty.install | C:\Program Files\PuTTY\putty.exe |
WinSCP | winscp.install | C:\Program Files (x86)\WinSCP\WinSCP.exe |
WinMerge | winmerge | C:\Program Files\WinMerge\WinMergeU.exe |
KeePassXC | keepassxc | C:\Program Files\KeePassXC\KeePassXC.exe |
'@
    Media = @'
VLC | vlc | C:\Program Files\VideoLAN\VLC\vlc.exe | sound.wav
MPC-HC | mpc-hc-clsid2 | C:\Program Files\MPC-HC\mpc-hc64.exe | sound.wav
Audacity | audacity | C:\Program Files\Audacity\Audacity.exe | sound.wav
foobar2000 | foobar2000 | C:\Program Files\foobar2000\foobar2000.exe | | foobar2000 v
OBS Studio | obs-studio.install | C:\Program Files\obs-studio\bin\64bit\obs64.exe |
HandBrake | handbrake.install | C:\Program Files\HandBrake\HandBrake.exe | | ^HandBrake
'@
    Pictures = @'
GIMP | gimp | C:\Program Files\GIMP*\bin\gimp-?.exe | picture.png | ~GIMP$
Inkscape | inkscape | C:\Program Files\Inkscape\bin\inkscape.exe | drawing.svg
Krita | krita | C:\Program Files\Krita (x64)\bin\krita.exe | picture.png
Paint.NET | paint.net | C:\Program Files\paint.net\paintdotnet.exe | picture.png
IrfanView | irfanview | C:\Program Files\IrfanView\i_view64.exe | picture.png
'@
    Documents = @'
LibreOffice Writer | libreoffice-fresh | C:\Program Files\LibreOffice\program\swriter.exe | letter.rtf
SumatraPDF | sumatrapdf.install | C:\Program Files\SumatraPDF\SumatraPDF.exe | paper.pdf
Adobe Reader | adobereader | C:\Program Files*\Adobe\Acrobat*\Acrobat\Acrobat.exe | paper.pdf
Thunderbird | thunderbird | C:\Program Files\Mozilla Thunderbird\thunderbird.exe |
Obsidian | obsidian | %LOCALAPPDATA%\Programs\Obsidian\Obsidian.exe |
calibre | calibre | C:\Program Files\Calibre2\calibre.exe | | ^calibre \W
Zotero | zotero | C:\Program Files*\Zotero\zotero.exe |
'@
    Talking = @'
Telegram | telegram.install | %APPDATA%\Telegram Desktop\Telegram.exe |
Discord | discord | %LOCALAPPDATA%\Discord\app-*\Discord.exe |
Signal | signal | %LOCALAPPDATA%\Programs\signal-desktop\Signal.exe |
Slack | slack | %LOCALAPPDATA%\slack\slack.exe | |
Zoom | zoom | C:\Program Files*\Zoom\bin\Zoom.exe |
qBittorrent | qbittorrent | C:\Program Files\qBittorrent\qbittorrent.exe | | ^qBittorrent
Bitwarden | bitwarden | C:\Program Files\Bitwarden\Bitwarden.exe |
GitHub Desktop | github-desktop | %LOCALAPPDATA%\GitHubDesktop\GitHubDesktop.exe |
Postman | postman | %LOCALAPPDATA%\Postman\Postman.exe |
'@
    Steam = @'
Steam | steam-client | C:\Program Files (x86)\Steam\steam.exe | | ~Sign in
'@
}

$files = (New-Item (Join-Path $env:USERPROFILE 'Unclose files') -ItemType Directory -Force).FullName
Set-Content "$files\note.txt" 'A test of Unclose.'
Set-Content "$files\letter.rtf" '{\rtf1\ansi A test of Unclose.}'
Set-Content "$files\drawing.svg" '<svg xmlns="http://www.w3.org/2000/svg" width="300" height="200"><circle cx="150" cy="100" r="60" fill="teal"/></svg>'
Compress-Archive "$files\note.txt" "$files\things.zip" -Force
Add-Type -AssemblyName System.Drawing
$picture = New-Object Drawing.Bitmap 300, 200
$picture.Save("$files\picture.png"); $picture.Dispose()
$sound = New-Object IO.BinaryWriter ([IO.File]::Create("$files\sound.wav")) # five minutes of silence
$length = 8000 * 300
$sound.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $sound.Write([int](36 + $length)); $sound.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt '))
$sound.Write(16); $sound.Write([int16]1); $sound.Write([int16]1); $sound.Write(8000); $sound.Write(8000); $sound.Write([int16]1); $sound.Write([int16]8)
$sound.Write([Text.Encoding]::ASCII.GetBytes('data')); $sound.Write($length); $sound.Write([byte[]](,128 * $length)); $sound.Close()
$pdf = "%PDF-1.4`n"; $at = @()
foreach ($part in '<</Type/Catalog/Pages 2 0 R>>', '<</Type/Pages/Kids[3 0 R]/Count 1>>', '<</Type/Page/Parent 2 0 R/MediaBox[0 0 300 200]>>') {
    $at += $pdf.Length; $pdf += "$($at.Count) 0 obj$part endobj`n"
}
$start = $pdf.Length
$pdf += "xref`n0 4`n0000000000 65535 f `n" + (($at | ForEach-Object { '{0:D10} 00000 n ' -f $_ }) -join "`n") + "`ntrailer<</Size 4/Root 1 0 R>>`nstartxref`n$start`n%%EOF"
[IO.File]::WriteAllText("$files\paper.pdf", $pdf)

function Find-Program([string]$name, [string]$path) {
    $found = Get-Item ([Environment]::ExpandEnvironmentVariables($path)) -ErrorAction SilentlyContinue | Select-Object -Last 1
    if ($found) { return $found.FullName }
    $shell = New-Object -ComObject WScript.Shell
    foreach ($menu in "$env:ProgramData\Microsoft\Windows\Start Menu", "$env:APPDATA\Microsoft\Windows\Start Menu", "$env:PUBLIC\Desktop", "$env:USERPROFILE\Desktop") {
        $link = Get-ChildItem $menu -Recurse -Filter "$name*.lnk" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($link) { return $shell.CreateShortcut($link.FullName).TargetPath }
    }
    $app = Get-StartApps | Where-Object { $_.Name -eq $name -and $_.AppID -match '!' } | Select-Object -First 1
    if ($app) { return "shell:AppsFolder\$($app.AppID)" }
}

$list = @(); $missing = @()
$before = Get-Date # some are started by their installer
foreach ($line in $programs[$Group] -split "`r?`n") {
    $name, $package, $path, $file, $title = $line -split '\|' | ForEach-Object Trim
    Write-Host "Installing $name"
    $out = choco install $package -y --no-progress --limit-output --execution-timeout 420 2>&1
    $program = Find-Program $name $path
    if (-not $program) { $missing += $name; $out | Select-Object -Last 12 | Out-Host; continue }
    $list += "$name`t$program`t$(if ($file) { "$files\$file" })`t$title"
}

# The first start asks about licenses and settings. That is not what is tried here, so everybody gets one start beforehand.
foreach ($line in $list) {
    $program = ($line -split "`t")[1]
    try { if ($program -like 'shell:*') { explorer.exe $program } else { Start-Process $program -WorkingDirectory (Split-Path $program) } } catch { Write-Host $_ }
    Start-Sleep 3
}
Start-Sleep $(if ($Group -eq 'Steam') { 180 } else { 30 }) # Steam first fetches the rest of itself
Get-Process | Where-Object { $_.StartTime -gt $before -and $_.Path -and $_.Path -notlike "$env:windir\*" } | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep 3

$env:UNCLOSE_PROGRAMS = Join-Path $env:RUNNER_TEMP 'programs.txt'
[IO.File]::WriteAllLines($env:UNCLOSE_PROGRAMS, [string[]]$list)
if ($missing) { Write-Host "Not installed, so not tried: $($missing -join ', ')" }
& "$PSScriptRoot/try-live.ps1" -Exe $Exe -Tests 'popular' -Pictures $Pictures
