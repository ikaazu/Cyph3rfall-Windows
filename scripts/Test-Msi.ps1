# Disposable GitHub-hosted runner only. Never touch an existing installation.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$target = "$env:SystemRoot\System32\Cyph3rfall.scr"
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
    (Test-Path -LiteralPath $target) -or ![Environment]::Is64BitProcess) {
    throw 'This installation test requires a clean hosted Windows runner.'
}
# Exercise the VM audit collectors in their intended Windows PowerShell host.
& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot 'Test-VmSecurity.ps1') -SelfTest
if ($LASTEXITCODE -ne 0) { throw 'VM audit self-test failed.' }
$packages = @(Get-ChildItem 'artifacts/msi/UNSIGNED-TEST/*/output/*-UNSIGNED-TEST.msi')
if ($packages.Count -ne 1) { throw 'Expected exactly one unsigned test build.' }
$package = $packages[0].FullName
$source = Join-Path $packages[0].Directory.Parent.FullName 'stage\Cyph3rfall.scr'
$expected = (Get-FileHash $source).Hash
function Invoke-MsiTest([string]$Action) {
    $log = Join-Path $env:RUNNER_TEMP "cyph3rfall-$Action.log"
    $arguments = '/{0} "{1}" /qn /norestart /L*v "{2}"' -f $Action,$package,$log
    $process = Start-Process "$env:SystemRoot\System32\msiexec.exe" -ArgumentList $arguments -Wait -PassThru
    if ($process.ExitCode -ne 0) {
        Select-String -Path $log -Pattern 'Return value 3|Product: Cyph3rfall' -Context 4,0
        throw "MSI $Action failed ($($process.ExitCode))"
    }
}
function Assert-InstalledSaver {
    if ((Get-FileHash -LiteralPath $target).Hash -ne $expected) { throw 'Wrong installed saver.' }
}
$sentinel = Join-Path $env:APPDATA 'Cyph3rfall\settings.json'
if (Test-Path $sentinel) { throw 'Existing user settings on runner.' }
New-Item -ItemType File -Path $sentinel -Value '{"test":true}' -Force | Out-Null
$before = (Get-FileHash $sentinel).Hash
foreach ($scenario in 'clean','legacy','reinstall') {
    Write-Host "Testing $scenario installation"
    if ($scenario -eq 'legacy') {
        & ./scripts/Build-ScreenSaver.ps1
        Copy-Item artifacts/saver/Cyph3rfall.scr $target
        if ((Get-Item $target).VersionInfo.FileVersion -ne '1.0.0.0') { throw 'Expected 1.0 fixture.' }
    }
    Invoke-MsiTest i
    try {
        Assert-InstalledSaver
        Remove-Item -LiteralPath $target
        Invoke-MsiTest fo
        Assert-InstalledSaver
    } finally { Invoke-MsiTest x }
    if (Test-Path $target) {
        Select-String -Path "$env:RUNNER_TEMP\cyph3rfall-x.log" -Pattern 'Component: Saver|Cyph3rfall.scr|Disallowing'
        throw 'Saver remains after removal.'
    }
    if (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Cyph3rfall' -Name InstallerVersion -ErrorAction SilentlyContinue) {
        throw 'Registration remains after removal.'
    }
    if ((Get-FileHash $sentinel).Hash -ne $before) { throw 'User settings changed.' }
}

# An unmanaged 1.1 must not be silently taken over, even if the name matches.
Copy-Item -LiteralPath $source -Destination $target
$log = Join-Path $env:RUNNER_TEMP 'cyph3rfall-collision.log'
$argsLine = '/i "{0}" /qn /norestart /L*v "{1}"' -f $package,$log
$collision = Start-Process "$env:SystemRoot\System32\msiexec.exe" -ArgumentList $argsLine -Wait -PassThru
if ($collision.ExitCode -ne 1603 -or !(Select-String -LiteralPath $log -SimpleMatch 'unmanaged Cyph3rfall.scr' -Quiet)) {
    throw 'Expected setup to refuse the unmanaged file.'
}
Assert-InstalledSaver
Write-Host 'Unmanaged file left intact.'
