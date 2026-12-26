param([Parameter(Mandatory)][string]$Executable)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$setup = Join-Path $root 'dist\Contour-Setup.exe'
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Contour.ipprokopiev.Win64_is1'
if (Test-Path -LiteralPath $key) { throw 'Existing installation detected. Test on a clean Windows profile.' }
$vc = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64'
if (!$vc.Installed -or $vc.Minor -lt 51) { throw 'Run this test with the Visual C++ x64 runtime already installed.' }
$work = Join-Path $root ('obj\Setup test ' + [guid]::NewGuid().ToString('N'))
$dir = Join-Path $work 'Contour'
New-Item -ItemType Directory -Path $work | Out-Null
Write-Host "Testing in $work"
$installed = Join-Path $dir 'Contour.exe'
$uninstall = Join-Path $dir 'unins000.exe'
$project = Join-Path $dir 'sample.cntr1'
$hash = (Get-FileHash -LiteralPath $Executable).Hash
function Invoke-ContourPackage([string]$File, [string]$Log, [string[]]$Options) {
    $flags = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="' + $work + '\' + $Log + '.log"')) + $Options
    $p = Start-Process -FilePath $File -ArgumentList $flags -Wait -PassThru -WindowStyle Hidden
    if ($p.ExitCode -ne 0) { throw "$Log failed with exit code $($p.ExitCode). See $work" }
}
try {
    foreach ($phase in @('install','reinstall')) {
        Invoke-ContourPackage $setup $phase @(('/DIR="' + $dir + '"'),'/MERGETASKS=!startmenu,!desktopicon')
        if ((Get-FileHash -LiteralPath $installed).Hash -ne $hash) { throw 'Installed EXE differs from the release.' }
        $entry = Get-ItemProperty -LiteralPath $key
        if ($entry.InstallLocation.TrimEnd('\') -ne $dir -or $entry.DisplayName -ne 'Contour') { throw 'Incorrect uninstaller registration.' }
        if ($phase -eq 'install') { Copy-Item -LiteralPath (Join-Path $root 'Examples\ReturnBox.cntr1') -Destination $project }
        Write-Host "$phase OK"
    }
    & $installed --test-ci | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'The installed app failed its self-test.' }
} finally {
    if (Test-Path -LiteralPath $uninstall) { Invoke-ContourPackage $uninstall 'uninstall' @() }
}
if ((Test-Path -LiteralPath $key) -or (Test-Path -LiteralPath $installed)) { throw 'Uninstall failed.' }
if ((Get-FileHash -LiteralPath $project).Hash -ne (Get-FileHash -LiteralPath (Join-Path $root 'Examples\ReturnBox.cntr1')).Hash) {
    throw 'The installer modified a user project.'
}
Remove-Item -LiteralPath $project
Write-Host 'Uninstall OK. Project preserved.'
