$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$height = git rev-list --first-parent --count HEAD
if ($LASTEXITCODE -ne 0) { throw "Cannot determine version" }
$version = "1.1.$([int]$height - 45)"
dotnet publish Contour.csproj -c Release "-p:Version=$version"
if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
Copy-Item bin/Release/net10.0-windows/win-x64/publish/Contour.exe Contour.next.exe
& .\Contour.next.exe --test-ci | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Release test failed" }
& .\Contour.next.exe --test | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Startup test failed" }
& "$PSScriptRoot\installer\package.ps1" -Executable "$PSScriptRoot\Contour.next.exe"
$exe = Join-Path $PSScriptRoot 'Contour.exe'
$session = (Get-Process -Id $PID).SessionId
$launch = @{FilePath=$exe; WindowStyle='Normal'}
$running = Get-Process -Name Contour -ErrorAction SilentlyContinue |
    Where-Object { $_.SessionId -eq $session -and $_.Path -eq $exe }
foreach ($old in $running) {
    if ($old.HasExited) { continue }
    $signal = [System.Threading.EventWaitHandle]::new(
        $true, [System.Threading.EventResetMode]::ManualReset, "Local\Contour.Update.$($old.Id)")
    try {
        if (!$old.CloseMainWindow() -and !$old.HasExited) {
            throw "Contour is busy. Close the active dialog before updating."
        }
        if (!$old.WaitForExit(10000)) {
            throw "Contour did not close. The running version has been kept."
        }
        if (!$signal.WaitOne(0)) { $launch.ArgumentList = @('--resume-update', $old.Id) }
    } finally { $signal.Dispose() }
}
$backup = $null
if (Test-Path -LiteralPath $exe) {
    $backup = Join-Path $PSScriptRoot ("Contour-" + [guid]::NewGuid() + ".old")
    Move-Item -LiteralPath $exe -Destination $backup
}
try { Move-Item -LiteralPath .\Contour.next.exe -Destination $exe }
catch { if ($backup) { Move-Item -LiteralPath $backup -Destination $exe }; throw }
if ($backup) { Remove-Item -LiteralPath $backup -ErrorAction SilentlyContinue }
Start-Process @launch
