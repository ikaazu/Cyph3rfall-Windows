# Generate a private test kit from trusted build inputs, never from the VM's target files.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Directory,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$MsiHash,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$SaverHash
)
$ErrorActionPreference = 'Stop'
$template = Get-Content -LiteralPath "$PSScriptRoot\Test-VmSecurity.ps1" -Raw
foreach ($pin in @{expectedMsi=$MsiHash;expectedScr=$SaverHash}.GetEnumerator()) {
    $pattern = '(?m)^\$' + $pin.Key + " = '[0-9a-fA-F]{64}'(?=\r?$)"
    $match = [regex]::Matches($template,$pattern)
    if ($match.Count -ne 1) { throw "Missing or ambiguous hash assignment for $($pin.Key)" }
    $template = $template.Replace($match[0].Value,('$' + $pin.Key + " = '$($pin.Value.ToLowerInvariant())'"))
}
New-Item -ItemType Directory -Path $Directory | Out-Null
$file = Join-Path $Directory 'Test-VmSecurity.ps1'
Set-Content -LiteralPath $file -Value $template -Encoding ASCII -NoNewline
$hash = (Get-FileHash -LiteralPath $file).Hash
@'
@echo off
setlocal
cd /d "%~dp0" || exit /b 1
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy RemoteSigned -File ".\Test-VmSecurity.ps1" -Msi ".\Cyph3rfall-Windows-1.1-x64.msi"
if errorlevel 1 echo Audit stopped. Check the report folder before retrying.
pause
'@ | Set-Content -LiteralPath "$Directory\Run-Audit.cmd" -Encoding ASCII
Write-Host "Private VM audit kit: $Directory"
Write-Host "Test-VmSecurity.ps1 SHA256: $hash"
Write-Host "Run-Audit.cmd SHA256: $((Get-FileHash -LiteralPath "$Directory\Run-Audit.cmd").Hash)"
