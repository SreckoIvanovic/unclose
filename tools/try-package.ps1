# The app as it comes from the Store: builds the package, installs it, tries out what works differently in there, and removes it
# again. For that, its own certificate has to be trusted, so this is only for the computers that GitHub tests on.
param([string]$Pictures) # a folder for pictures of the screen
if (-not $env:CI) { throw 'This would trust a certificate and install the package.' }
. "$PSScriptRoot/checks.ps1"
$root = Split-Path $PSScriptRoot
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Package
{
    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivation { void ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string app, [MarshalAs(UnmanagedType.LPWStr)] string switches, int options, out int process); }
    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] private class Activation { }
    /// <summary>What the Start menu does, but with switches.</summary>
    public static int Start(string app, string switches)
    {
        int process;
        ((IActivation)new Activation()).ActivateApplication(app, switches, 0, out process);
        return process;
    }
}
'@

'--- the package'
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'store/Build-Msix.ps1')
Assert ($LASTEXITCODE -eq 0) 'The package was not built.'
$file = Get-Item (Join-Path $root 'store/out/*.msix')
$identity = ([xml](Get-Content (Join-Path $root 'store/AppxManifest.xml'))).Package.Identity
$certificate = New-SelfSignedCertificate -Type CodeSigningCert -Subject $identity.Publisher -CertStoreLocation Cert:\CurrentUser\My
$public = Join-Path (New-Folder) 'unclose.cer'
$null = Export-Certificate -Cert $certificate -FilePath $public
$null = Import-Certificate -FilePath $public -CertStoreLocation Cert:\LocalMachine\TrustedPeople
$signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" | Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
& $signtool.FullName sign /fd SHA256 /sha1 $certificate.Thumbprint $file.FullName
Assert ($LASTEXITCODE -eq 0) 'The package was not signed.'
Add-AppxPackage $file.FullName
$package = Get-AppxPackage $identity.Name
Assert ($null -ne $package) 'The package is not installed.'
"$($package.PackageFullName), $($package.SignatureKind)"
$data = Join-Path $env:LOCALAPPDATA "Packages\$($package.PackageFamilyName)\LocalState"
function Start-Packaged([string]$Switches) {
    $app = Get-Process -Id ([Package]::Start("$($package.PackageFamilyName)!Unclose", $Switches))
    $null = $app.Handle
    $app
}

try {
    '--- the first start and its lesson'
    $app = Start-Packaged
    $window = Wait-Window $app 'Unclose'
    Save-Screen 'package-welcome'
    Close-Window $window
    Wait-Until { -not (Find-Window 'Unclose') } 10 'The window does not close.'
    Send-Shortcut
    $window = Wait-Window $app 'Unclose'
    $switch = (Find-Part $window 'Start with Windows')[0].GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    $switch.Toggle()
    Wait-Log 'Start with Windows: on' 10
    (Find-Part $window 'Done')[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Assert (Test-Path (Join-Path $data 'settings.json')) 'The settings are somewhere else.'
    Assert (-not (Test-Path (Join-Path $env:APPDATA 'Unclose'))) 'It wrote something outside of its package.'

    '--- a program that comes back has to find its own files, not the ones of the package'
    # What a packaged app starts by itself writes into a hidden folder of the package instead.
    # The sample is a copy of the test program, marked as a program with windows, so that it gets no console.
    $test = Get-Item (Join-Path $root 'tests/Unclose.LiveTests/bin/Release/*/Unclose.LiveTests.exe')
    $bytes = [IO.File]::ReadAllBytes($test.FullName)
    $bytes[[BitConverter]::ToInt32($bytes, 0x3C) + 0x5C] = 2
    $sample = Join-Path $test.DirectoryName 'Unclose sample.exe'
    [IO.File]::WriteAllBytes($sample, $bytes)
    $mark = Join-Path $env:LOCALAPPDATA 'Unclose sample.txt'
    $first = Open-Window $sample 'Unclose sample files'
    Assert (Test-Path $mark) 'The sample program did not write its file.'
    Close-Window $first
    Wait-Log 'kept' 10
    Start-Sleep 1
    Remove-Item $mark
    Send-Shortcut
    Wait-Until { Find-Window 'Unclose sample files' } 20 'The sample program did not come back.'
    Wait-Until { Test-Path $mark } 5 'It came back inside of the package.'
    Save-Screen 'package-reopened'
    Wait-Log 'Reopened Program: Done' 20
    Get-Process 'Unclose sample' | Stop-Process

    '--- a folder'
    $folder = New-Folder
    $shell = New-Object -ComObject Shell.Application
    function Get-Mine { @($shell.Windows()) | Where-Object { $_.Document.Folder.Self.Path -eq $folder } }
    Start-Process explorer.exe -ArgumentList "`"$folder`""
    Wait-Until { Get-Mine } 30 'The folder did not open.'
    Start-Sleep 3
    $before = Measure-Log 'kept'
    (Get-Mine).Quit()
    Wait-Log 'kept' 10 -Times ($before + 1)
    Send-Shortcut
    Wait-Until { Get-Mine } 20 'The folder did not come back.'
    Start-Sleep 2
    Save-Screen 'package-folder'
    (Get-Mine).Quit()

    '--- the settings'
    $second = Start-Packaged
    $window = Wait-Window $app 'Unclose settings'
    Assert ($second.WaitForExit(10000)) 'It runs twice.'
    $switch = (Find-Part $window 'Start with Windows')[0].GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    Assert ($switch.Current.ToggleState -eq 'On') 'The settings do not know that it starts with Windows.'
    Save-Screen 'package-settings'
    $switch.Toggle()
    Wait-Log 'Start with Windows: off' 10
}
finally {
    '--- the log'
    Write-Host ((Get-Log) -join "`n")
}

'--- removing it'
Remove-AppxPackage $package.PackageFullName
Wait-Until { -not (Get-Process Unclose -ErrorAction SilentlyContinue) } 10 'It still runs.'
Wait-Until { -not (Test-Path $data) } 20 'Its files are still there.'
'Nothing is left.'

'--- what Microsoft checks when it gets the package (Windows App Certification Kit)'
$kit = "${env:ProgramFiles(x86)}\Windows Kits\10\App Certification Kit\appcert.exe"
$report = Join-Path $(if ($Pictures) { (New-Item -ItemType Directory -Force $Pictures).FullName } else { New-Folder }) 'certification.xml'
& $kit reset | Out-Null
& $kit test -appxpackagepath $file.FullName -reportoutputpath $report | Select-Object -Last 5
Assert (Test-Path $report) 'The kit wrote no report.'
# One optional test always fails: "Blocked executables" finds names like "bash" and "cdB" in Unclose.exe. They come from .NET, which is
# part of that file. What the app itself starts is what somebody closed, through File Explorer.
$found = ([xml](Get-Content $report -Raw)).REPORT
foreach ($test in $found.SelectNodes('//TEST')) {
    $result = $test.SelectSingleNode('RESULT').InnerText.Trim()
    "$result  $($test.NAME)$(if ($test.OPTIONAL -eq 'TRUE') { ' (optional)' })"
    if ($result -ne 'PASS') { $test.SelectNodes('.//MESSAGE') | Select-Object -First 10 | ForEach-Object { "      $($_.TEXT)" } }
}
"All in all: $($found.OVERALL_RESULT)"
Assert ($found.OVERALL_RESULT -ne 'FAIL') 'Microsoft would not take the package.'
