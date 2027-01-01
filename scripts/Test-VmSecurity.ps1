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
$reportRoot = Join-Path $env:LOCALAPPDATA 'Cyph3rfall-VM-Audit'
$report = Join-Path $reportRoot ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $reportRoot -Force | Out-Null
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
function Save-Phase($Label,$State = (Get-Inventory)) {
    Save-Data $Label $state
    if ($Label -ne 'Before') {
        $changes = @(Compare-Inventory $baseline $state)
        Save-Data "$Label-changes" $changes
        foreach ($change in $changes) {
            if ($change -match ' (service/|task/|desktop/|HK.*\\Run(Once)?/)') {
                if ($notes -notcontains $change) { Write-Finding $change }
            } else { Write-Host $change }
        }
    }
    return $state
}
function Test-Registration($State) {
    return @($State.Keys | Where-Object { $_ -match '^uninstall/|\\Cyph3rfall/InstallerVersion$' }).Count -gt 0
}
function Save-Checkpoint([string]$Next) {
    $data = @{Next=$Next; MsiHash=$expectedMsi; SaverHash=$expectedScr; UTC=[datetime]::UtcNow.ToString('o')}
    $file = Join-Path $report 'Checkpoint.json'
    $tmp = "$file.tmp"
    $data | ConvertTo-Json | Set-Content -LiteralPath $tmp -Encoding UTF8
    if ([IO.File]::Exists($file)) { [IO.File]::Replace($tmp,$file,"$file.previous") }
    else { [IO.File]::Move($tmp,$file) }
}
function Read-Inventory([string]$Name) {
    $saved = Get-Content -Raw -LiteralPath "$report\$Name.json" | ConvertFrom-Json
    $state = @{}
    foreach ($prop in $saved.PSObject.Properties) { $state[$prop.Name] = $prop.Value }
    if (!$state.ContainsKey('desktop/ScreenSaveActive')) { throw "Incomplete $Name inventory." }
    return $state
}
function Test-Ready($State) {
    return ($State.ContainsKey($saver) -and $State['HKLM:\Software\Cyph3rfall/InstallerVersion'] -eq '1.1.0' -and
        @($State.Keys | Where-Object { $_ -like 'uninstall/*' }).Count -gt 0)
}
function Test-Removed($State) {
    return (!$State.ContainsKey($saver) -and !(Test-Registration $State))
}
function Complete-Removal($BeforeRemoval) {
    Write-Host 'Choose another saver if needed. Uninstall via Installed apps. Leave this window open.'
    Write-Host 'Checking automatically. Wait for REMOVAL RECORDED before signing out.'
    $deadline = [datetime]::UtcNow.AddHours(1)
    while ($true) {
        if ([datetime]::UtcNow -ge $deadline) { throw 'Still waiting for removal. Reopen the audit and choose RESUME.' }
        if (Test-Path -LiteralPath $saver) { Start-Sleep -Seconds 3; continue }
        if (Test-Removed (Get-Inventory)) {
            # Let the Windows Installer transaction settle before taking the final inventory.
            Start-Sleep -Seconds 3
            $after = Get-Inventory
            if (Test-Removed $after) { break }
        }
        Start-Sleep -Seconds 5
    }
    $null = Save-Phase Removed $after
    foreach ($key in $BeforeRemoval.Keys) {
        if ($key -match '\\Cyph3rfall\\(window|settings)\.json$' -and $BeforeRemoval[$key] -ne $after[$key]) {
            Write-Finding "Settings changed during removal: $key"
        }
    }
    Save-Checkpoint Complete
    Write-Host "REMOVAL RECORDED. Review Removed.json, Removed-changes.json, policy files and review.txt in $report" -ForegroundColor Green
}
function Invoke-Session($Label) {
    $mode = '/c'
    if ($label -eq 'Saver') { $mode = '/s' }
    if ($label -eq 'Update') {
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
}
if ($SelfTest) {
    $report = Join-Path $env:TEMP ('Cyph3rfall-SelfTest-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $report | Out-Null
    $inventory = Get-Inventory
    if (!(Test-Removed $inventory) -or (Test-Ready $inventory)) { throw 'Unexpected initial state' }
    $fake = $inventory.Clone()
    $fake[$saver] = 'fixture'
    $fake['HKLM:\Software\Cyph3rfall/InstallerVersion'] = '1.1.0'
    if ((Test-Ready $fake) -or (Test-Removed $fake)) { throw 'Partial install accepted' }
    $fake['uninstall/test'] = '1.1.0'
    if (!(Test-Ready $fake)) { throw 'Ready check failed' }
    $fake.Remove($saver)
    if (Test-Removed $fake) { throw 'Registration ignored' }
    $baseline = Save-Phase Before $inventory
    $null = Read-Inventory Before
    Save-Checkpoint Install
    Save-Checkpoint Removal
    Complete-Removal $inventory
    if ((Get-Content "$report\Checkpoint.json" -Raw | ConvertFrom-Json).Next -ne 'Complete' -or
        !(Test-Path "$report\Removed.json") -or !(Test-Path "$report\Removed-changes.json")) {
        throw 'Missing removal reports'
    }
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
$next = 'Before'
# Resume only a matching unfinished run in this user's private report directory.
$pending = Get-ChildItem -LiteralPath $reportRoot -Directory |
    Where-Object { $_.Name -match '^[0-9a-f]{32}$' -and (Test-Path -LiteralPath "$($_.FullName)\Checkpoint.json") } |
    Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if ($pending) {
    $saved = Get-Content -Raw -LiteralPath "$($pending.FullName)\Checkpoint.json" | ConvertFrom-Json
    if ($saved.Next -ne 'Complete' -and $saved.MsiHash -eq $expectedMsi -and $saved.SaverHash -eq $expectedScr) {
        Write-Host "Interrupted run: $($pending.FullName) | Next: $($saved.Next)"
        $answer = Read-Host 'Type RESUME to continue this run or NEW for a clean VM. Anything else stops'
        if ($answer -eq 'RESUME') {
            $report = $pending.FullName
            $next = $saved.Next
        } elseif ($answer -ne 'NEW') { return }
    }
}
New-Item -ItemType Directory -Path $report -Force | Out-Null
Write-Host "Private report folder: $report"
$lock = [IO.File]::Open("$report\session.lock",'OpenOrCreate','ReadWrite','None')
try {
    Assert-Binary $Msi $expectedMsi
    Add-Content -LiteralPath "$report\review.txt" -Value "Audit opened at $([datetime]::UtcNow.ToString('o')) | $next" -Encoding UTF8
    if ($next -eq 'Before') {
        $baseline = Save-Phase Before
        if (!(Test-Removed $baseline)) { throw 'Existing installation. Restore a clean VM snapshot.' }
        $next = 'Install'
        Save-Checkpoint $next
    } else {
        $baseline = Read-Inventory Before
        Write-Finding "Resumed $next at $([datetime]::UtcNow.ToString('o')). Check the monitoring gap."
    }
    if ($next -eq 'Install') {
        Write-Host "Install through Explorer now: $Msi"
        do {
            $answer = Read-Host 'Record SmartScreen/UAC prompts. After successful installation press Enter, or type PAUSE'
            if ($answer -eq 'PAUSE') { return }
            $installed = Get-Inventory
            if (Test-Ready $installed) { break }
            Write-Warning 'Waiting for Cyph3rfall.scr, version 1.1.0 and MSI registration. Finish setup or pause to investigate.'
        } while ($true)
        Assert-Binary $saver $expectedScr
        $null = Save-Phase Installed $installed
        $next = 'Settings'
        Save-Checkpoint $next
    }
    $labels = @('Settings','Saver','Update','PreRemoval','Removal')
    $index = [array]::IndexOf($labels,[string]$next)
    if ($index -lt 0) { throw "Unknown checkpoint: $next" }
    for (; $index -lt 3; $index++) {
        $label = $labels[$index]
        if ($label -eq 'Update' -and (Read-Host 'Optional GitHub check. Type YES to monitor Check for Updates') -ne 'YES') {
            Write-Finding 'Update skipped'
        } else {
            Invoke-Session $label
            $null = Save-Phase "After$label"
        }
        Save-Checkpoint $labels[$index+1]
    }
    if ($next -eq 'Removal') {
        $preRemoval = Read-Inventory PreRemoval
    } else {
        $preRemoval = Get-Inventory
        if (!(Test-Ready $preRemoval)) { throw 'Installation missing before the removal checkpoint.' }
        $null = Save-Phase PreRemoval $preRemoval
        Save-Checkpoint Removal
    }
    Complete-Removal $preRemoval
} catch {
    Add-Content -LiteralPath "$report\review.txt" -Value "Stopped: $_" -Encoding UTF8
    throw
} finally { $lock.Dispose() }
