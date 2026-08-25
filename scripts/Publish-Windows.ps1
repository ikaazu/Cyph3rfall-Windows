[CmdletBinding()]
param(
    [ValidateSet('All', 'FrameworkDependent', 'Portable', 'PortableCompressed', 'PortableReadyToRun')]
    [string[]] $Profile = @('All'),
    [switch] $NoRestore
)

$ErrorActionPreference = 'Stop'

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$projectPath = Join-Path $repositoryRoot 'src\Cyph3rfall\Cyph3rfall.csproj'
$publishRoot = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot 'artifacts\publish'))
$profileNames = @('FrameworkDependent', 'Portable', 'PortableCompressed', 'PortableReadyToRun')

if ($Profile -notcontains 'All') {
    $profileNames = $Profile
}

New-Item -ItemType Directory -Force -Path $publishRoot | Out-Null
$results = foreach ($profileName in $profileNames) {
    $outputPath = [System.IO.Path]::GetFullPath((Join-Path $publishRoot $profileName))
    if (-not $outputPath.StartsWith($publishRoot + [System.IO.Path]::DirectorySeparatorChar,
            [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean a publish directory outside $publishRoot"
    }

    if (Test-Path -LiteralPath $outputPath) {
        Remove-Item -LiteralPath $outputPath -Recurse -Force
    }

    $arguments = @(
        'publish', $projectPath,
        '--configuration', 'Release',
        '--runtime', 'win-x64',
        '--property', "PublishProfile=$profileName",
        '--nologo'
    )
    if ($NoRestore) { $arguments += '--no-restore' }

    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    & dotnet @arguments
    $exitCode = $LASTEXITCODE
    $stopwatch.Stop()
    if ($exitCode -ne 0) {
        throw "Publishing profile '$profileName' failed with exit code $exitCode."
    }

    $files = @(Get-ChildItem -LiteralPath $outputPath -File -Recurse)
    $executable = $files | Where-Object Name -EQ 'Cyph3rfall.exe' | Select-Object -First 1
    if ($null -eq $executable) {
        throw "Publishing profile '$profileName' did not produce Cyph3rfall.exe."
    }

    [pscustomobject]@{
        Profile = $profileName
        ElapsedSeconds = [Math]::Round($stopwatch.Elapsed.TotalSeconds, 3)
        FileCount = $files.Count
        TotalBytes = ($files | Measure-Object Length -Sum).Sum
        ExecutableBytes = $executable.Length
        Sha256 = (Get-FileHash -LiteralPath $executable.FullName -Algorithm SHA256).Hash
        OutputPath = $outputPath
    }
}

$metricsPath = Join-Path $publishRoot 'publish-metrics.json'
$results | ConvertTo-Json | Set-Content -LiteralPath $metricsPath -Encoding UTF8
$results | Format-Table Profile, ElapsedSeconds, FileCount, TotalBytes, ExecutableBytes -AutoSize
Write-Host "Metrics saved to $metricsPath"
