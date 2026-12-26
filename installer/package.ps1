param([Parameter(Mandatory)][string]$Executable)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$payload = Get-Item -LiteralPath $Executable
if ($payload.Length -gt 150000000) { throw 'Contour exceeds the automatic update size limit.' }
$tools = Join-Path $root 'obj\packaging'
$compiler = Join-Path $tools 'Inno\ISCC.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    New-Item -ItemType Directory -Force -Path $tools | Out-Null
    $setup = Join-Path $tools 'innosetup-6.7.4.exe'
    $hash = 'A549929319F9120716677C685535CA4671E4B937B5FDC87E2585F32D8EB30E8C'
    if (!(Test-Path -LiteralPath $setup)) {
        Invoke-WebRequest -Uri 'https://github.com/jrsoftware/issrc/releases/download/is-6_7_4/innosetup-6.7.4.exe' -OutFile $setup -TimeoutSec 120
    }
    if ((Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash -ne $hash) { throw 'Inno Setup hash mismatch.' }
    $options = @('/VERYSILENT','/CURRENTUSER','/PORTABLE=1','/NORESTART','/SUPPRESSMSGBOXES',('/DIR="' + $tools + '\Inno"'))
    $process = Start-Process -FilePath $setup -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw 'Could not extract the Inno Setup compiler.' }
}
& $compiler /Q "/DPayload=$($payload.FullName)" "$PSScriptRoot\Contour.iss"
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
$installer = Get-Item -LiteralPath (Join-Path $root 'dist\Contour-Setup.exe')
if ($installer.VersionInfo.FileVersionRaw -ne $payload.VersionInfo.FileVersionRaw) { throw 'Installer version mismatch.' }
Write-Host "Installer $($installer.FullName) ($($installer.VersionInfo.FileVersionRaw))"
