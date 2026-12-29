# Runs live tests against the finished app and keeps the pictures they take. See tests/Unclose.LiveTests.
param([Parameter(Mandatory)][string]$Exe, [string[]]$Tests, [string]$Pictures)
if (-not $env:CI) { throw 'This is for the computers that GitHub tests on. Here, start Unclose.LiveTests.exe yourself.' }
$ErrorActionPreference = 'Stop'
$env:UNCLOSE_EXE = (Resolve-Path $Exe).Path
$live = Get-Item "$PSScriptRoot/../tests/Unclose.LiveTests/bin/Release/*/Unclose.LiveTests.exe"
$failed = 0
foreach ($group in $Tests) { # "a b" runs in one go, "a", "b" one after the other
    & $live.FullName ($group -split ' ')
    $failed += $LASTEXITCODE
}
$screens = Join-Path $live.DirectoryName 'work/screens'
if ($Pictures -and (Test-Path $screens)) { Copy-Item $screens $Pictures -Recurse }
if ($failed) { throw "$failed checks failed." }
