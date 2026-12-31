#requires -Version 5.1
# Interactive, clean Windows 11 x64 VM only. No elevation or policy changes.
[CmdletBinding(DefaultParameterSetName='VM')]
param(
    [Parameter(ParameterSetName='VM')]
    [string]$Msi = "$env:USERPROFILE\Downloads\Cyph3rfall-Windows-1.1-x64.msi",
    [Parameter(Mandatory,ParameterSetName='Diagnostics')]
    [switch]$SelfTest
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($env:OS -ne 'Windows_NT' -or ![Environment]::Is64BitProcess -or $PSVersionTable.PSEdition -ne 'Desktop') {
    throw 'Use 64-bit Windows PowerShell 5.1.'
}
$expectedMsi = '023806597a26f7468eaa5c7a78711985267301db71c9f33cf931d993d23709ab'
$expectedScr = 'cbefe4db438f78ce51e0f0be34bb877fc7c466bf401e4bd632f12c4a2dd636f9'
$saver = "$env:SystemRoot\System32\Cyph3rfall.scr"
$report = Join-Path $env:LOCALAPPDATA ('Cyph3rfall-VM-Audit\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $report -Force | Out-Null
Write-Host "Private report folder: $report"
$notes = New-Object 'System.Collections.Generic.List[string]'
function Write-Finding([string]$Message) {
    $notes.Add($Message)
    Write-Warning $Message
    Add-Content -LiteralPath "$report\review.txt" -Value $Message -Encoding UTF8
}
function Save-Data($Name,$Data) {
    ConvertTo-Json -InputObject $Data -Depth 7 | Set-Content -LiteralPath "$report\$Name.json" -Encoding UTF8
}
function Assert-Binary($Path,$Expected) {
    $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    if ($hash -ne $Expected) { throw "Unexpected SHA-256 for $Path ($hash). Stop." }
    $sig = Get-AuthenticodeSignature -LiteralPath $Path
    if ($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or
        $sig.SignerCertificate.GetNameInfo('SimpleName',$false) -ne 'Gregory Stock') {
        throw "Signature, timestamp or publisher check failed for $Path."
    }
    Write-Host "Verified hash and timestamped Gregory Stock signature: $Path"
    Save-Data ([IO.Path]::GetFileName($Path)) @{Hash=$hash; Publisher=$sig.SignerCertificate.Subject; TimestampSigner=$sig.TimeStamperCertificate.Subject}
}
function Get-Inventory {
    $items = @{}
    foreach ($service in Get-Service) { $items["service/$($service.Name)"] = 'present' }
    try {
        foreach ($task in Get-ScheduledTask) {
            $items["task/$($task.TaskPath)$($task.TaskName)"] = 'present'
        }
    } catch { Write-Finding "Task inventory incomplete: $_" }
    foreach ($root in 'HKCU:\Software','HKLM:\Software','HKLM:\Software\WOW6432Node') {
        foreach ($sub in 'Microsoft\Windows\CurrentVersion\Run','Microsoft\Windows\CurrentVersion\RunOnce','Cyph3rfall') {
            $path = "$root\$sub"
            if (Test-Path -LiteralPath $path) {
                $key = Get-Item -LiteralPath $path
                foreach ($n in $key.GetValueNames()) { $items["$path/$n"] = [string]$key.GetValue($n) }
            }
        }
        $uninstall = "$root\Microsoft\Windows\CurrentVersion\Uninstall"
        if (Test-Path $uninstall) {
            foreach ($key in Get-ChildItem -LiteralPath $uninstall) {
                if ($key.GetValue('DisplayName') -like 'Cyph3rfall*') {
                    $items["uninstall/$($key.PSChildName)"] = [string]$key.GetValue('DisplayVersion')
                }
            }
        }
    }
    $desktop = Get-Item 'HKCU:\Control Panel\Desktop'
    foreach ($n in 'SCRNSAVE.EXE','ScreenSaveActive','ScreenSaveTimeOut','ScreenSaverIsSecure') {
        $items["desktop/$n"] = [string]$desktop.GetValue($n,'(absent)')
    }
    foreach ($file in @($saver,"$env:APPDATA\Cyph3rfall\settings.json","$env:LOCALAPPDATA\Cyph3rfall\window.json")) {
        if (Test-Path -LiteralPath $file -PathType Leaf) { $items[$file] = (Get-FileHash -LiteralPath $file).Hash }
    }
    return $items
}
function Compare-Inventory($Old,$New) {
    foreach ($k in (@($Old.Keys) + @($New.Keys) | Sort-Object -Unique)) {
        if (!$Old.ContainsKey($k)) { "Added $k" }
        elseif (!$New.ContainsKey($k)) { "Removed $k" }
        elseif ($Old[$k] -cne $New[$k]) { "Changed $k" }
    }
}
function Get-Sockets([int]$ProcessId) {
    $lines = & "$env:SystemRoot\System32\netstat.exe" -ano
    if ($LASTEXITCODE -ne 0) { throw 'netstat failed' }
    foreach ($line in $lines) {
        if ($line -match "^\s*(TCP|UDP)\s+.+\s+$ProcessId\s*$") { $line.Trim() }
    }
}
function Save-Policy([int]$ProcessId,$Label) {
    try {
        $p = Get-ProcessMitigation -Id $ProcessId -ErrorAction Stop
        if (!$p) { throw 'No policy returned.' }
        $view = $p | Out-String -Width 240
        $view | Set-Content -LiteralPath "$report\$Label-policy.txt" -Encoding UTF8
        if ($view -notmatch 'DEP' -or $view -notmatch 'CFG|Control Flow Guard') {
            Write-Finding "$Label policy output incomplete. Review manually."
        }
    } catch { Write-Finding "$Label policy unavailable: $_" }
}
function Watch-Session($Process,$Label,$Seconds) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $seen = @{}
    $samples = 0
    Save-Policy $Process.Id "$Label-start"
    while (!$Process.HasExited -and $timer.Elapsed.TotalSeconds -lt $Seconds) {
        try {
            foreach ($row in Get-Sockets $Process.Id) { $seen[$row] = $true }
            $samples++
        } catch { Write-Finding "$Label monitoring failed: $_"; break }
        Start-Sleep -Milliseconds 300
    }
    if (!$Process.HasExited) { Save-Policy $Process.Id "$Label-end" }
    $elapsed = $timer.Elapsed.TotalSeconds
    Save-Data $Label @{ProcessId=$Process.Id; Seconds=$elapsed; Samples=$samples; Sockets=@($seen.Keys)}
    if (!$samples -or $elapsed -lt $Seconds) { Write-Finding "$Label incomplete. Only $samples samples in $elapsed seconds." }
    if ($seen.Count -and $Label -ne 'Update') { Write-Finding "$Label socket activity observed. Review $Label.json." }
    if (!$seen.Count -and $Label -eq 'Update') { Write-Finding 'No update socket captured. Verify the result in Settings.' }
    Write-Host "$Label captured $samples samples and $($seen.Count) distinct socket rows."
}
if ($SelfTest) {
    $inventory = Get-Inventory
    if (!$inventory.ContainsKey('desktop/ScreenSaveActive')) { throw 'Missing baseline' }
    $diff = @(Compare-Inventory @{old=1;both=1} @{new=1;both=2})
    if (($diff -join ',') -ne 'Changed both,Added new,Removed old') { throw 'Diff failed' }
    Watch-Session (Get-Process -Id $PID) 'Diagnostic' 2
    if (!(Get-Content "$report\Diagnostic.json" -Raw | ConvertFrom-Json).Samples) { throw 'No samples' }
    Write-Host 'Collector self-test completed. This does not exercise the signed build.'
    return
}
$identity = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if ($identity.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Use a non-elevated window.' }
if ([Environment]::OSVersion.Version.Build -lt 22000 -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64' -or
    (Get-Item 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').GetValue('InstallationType') -ne 'Client') {
    throw 'Requires a Windows 11 x64 client VM.'
}
$Msi = (Get-Item -LiteralPath $Msi).FullName
Assert-Binary $Msi $expectedMsi
function Save-Phase($Label) {
    $state = Get-Inventory
    Save-Data $Label $state
    if ($Label -ne 'Before') {
        $changes = @(Compare-Inventory $baseline $state)
        Save-Data "$Label-changes" $changes
        foreach ($change in $changes) {
            Write-Host $change
            if ($change -match ' (service/|task/|desktop/|HK.*\\Run(Once)?/)') { Write-Finding "$Label $change" }
        }
    }
    return $state
}
function Test-Registration($State) {
    return @($State.Keys | Where-Object { $_ -match '^uninstall/|\\Cyph3rfall/InstallerVersion$' }).Count -gt 0
}
$baseline = Save-Phase Before
if ((Test-Path -LiteralPath $saver) -or (Test-Registration $baseline)) { throw 'Existing installation. Restore a clean VM snapshot.' }
Write-Host "Install through Explorer now: $Msi"
Read-Host 'Record any SmartScreen/UAC prompts. After successful installation press Enter' | Out-Null
$installed = Save-Phase Installed
Assert-Binary $saver $expectedScr
if ($installed['HKLM:\Software\Cyph3rfall/InstallerVersion'] -ne '1.1.0' -or
    !@($installed.Keys | Where-Object { $_ -like 'uninstall/*' }).Count) { throw 'Missing MSI registration or unexpected version.' }
foreach ($label in 'Settings','Saver','Update') {
    $mode = '/c'
    if ($label -eq 'Saver') { $mode = '/s' }
    if ($label -eq 'Update') {
        if ((Read-Host 'Optional GitHub check. Type YES to monitor while you click Check for Updates') -ne 'YES') {
            Write-Finding 'Update skipped'; continue
        }
        Write-Host 'Click Check for Updates once as soon as Settings opens. Record the result.'
    } else { Write-Host 'Leave mouse and keyboard alone for 20 seconds after launch.' }
    Read-Host "Press Enter to start $label" | Out-Null
    Assert-Binary $saver $expectedScr
    $info = [Diagnostics.ProcessStartInfo]::new($saver,$mode)
    $info.UseShellExecute = $false
    if ($label -eq 'Saver') { Start-Sleep -Seconds 2 }
    $child = [Diagnostics.Process]::Start($info)
    Watch-Session $child $label 20
    if (!$child.HasExited) {
        Write-Host 'Close Settings or dismiss the saver now.'
        if (!$child.WaitForExit(90000)) { throw 'Session still running. No process was stopped.' }
    }
    if ($child.ExitCode -ne 0) { Write-Finding "$label exited with $($child.ExitCode)" }
    $null = Save-Phase "After$label"
}
$preRemoval = Save-Phase PreRemoval
Read-Host 'Choose another saver if needed. Uninstall via Installed apps, then press Enter' | Out-Null
$after = Save-Phase Removed
if ((Test-Path -LiteralPath $saver) -or (Test-Registration $after)) { throw 'Saver or registration remains after removal.' }
foreach ($key in $preRemoval.Keys) {
    if ($key -match '\\Cyph3rfall\\(window|settings)\.json$' -and $preRemoval[$key] -ne $after[$key]) {
        Write-Finding "Settings changed during removal: $key"
    }
}
Write-Host "Removal checks completed. Review policy files, changes and $($notes.Count) notices in $report"
