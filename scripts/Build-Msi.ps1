#requires -Version 5.1
[CmdletBinding(DefaultParameterSetName='Signed')]
param(
    [Parameter(Mandatory,ParameterSetName='Test')][switch]$UnsignedTest,
    [Parameter(ParameterSetName='Signed')][string]$SignTool = $env:CYPH3RFALL_SIGNTOOL,
    [Parameter(ParameterSetName='Signed')][string]$Dlib = $env:CYPH3RFALL_DLIB,
    [Parameter(ParameterSetName='Signed')][string]$Metadata = $env:CYPH3RFALL_METADATA
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT' -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64') {
    throw 'Use x64 PowerShell on Windows.'
}
$version = '1.1.0'
$display = '1.1'
$root = Split-Path $PSScriptRoot -Parent
if (!$UnsignedTest) {
    foreach ($path in @($SignTool,$Dlib,$Metadata)) {
        if (!$path -or ![IO.Path]::IsPathRooted($path) -or !(Test-Path -LiteralPath $path -PathType Leaf)) {
            throw 'Supply full paths for SignTool, Dlib and Metadata. Only -UnsignedTest skips signing.'
        }
    }
    $profile = Get-Content -LiteralPath $Metadata -Raw | ConvertFrom-Json
    if (!$profile.CodeSigningAccountName -or !$profile.CertificateProfileName -or
        $profile.Endpoint -notmatch '^https://[a-z0-9-]+\.codesigning\.azure\.net/?$') {
        throw 'Check the Microsoft Artifact Signing account, profile and regional endpoint.'
    }
}
function Invoke-DotnetBuildStep {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed ($LASTEXITCODE)" }
}
function Protect-ReleaseFile([string]$Path) {
    $description = if ([IO.Path]::GetExtension($Path) -eq '.msi') {
        "Cyph3rfall $display Setup"
    } else { "Cyph3rfall $display Screen Saver" }
    & $SignTool sign /d $description /fd SHA256 /tr http://timestamp.acs.microsoft.com /td SHA256 /dlib $Dlib /dmdf $Metadata $Path
    if ($LASTEXITCODE -ne 0) { throw "Signing failed for $Path" }
    & $SignTool verify /pa /all /tw /v $Path
    if ($LASTEXITCODE -ne 0) { throw "Verification failed for $Path" }
    $signature = Get-AuthenticodeSignature -LiteralPath $Path
    if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate -or
        $signature.SignerCertificate.GetNameInfo('SimpleName',$false) -ne 'Gregory Stock') {
        throw "Unexpected publisher, invalid signature or missing timestamp on $Path"
    }
}
$kind = if ($UnsignedTest) { 'UNSIGNED-TEST' } else { 'signed' }
$work = Join-Path $root "artifacts\msi\$kind\$([guid]::NewGuid().ToString('N'))"
$stage = Join-Path $work 'stage'
$saver = Join-Path $stage 'Cyph3rfall.scr'
$msi = Join-Path $stage 'Cyph3rfall.msi'
$versions = @("-p:Version=$version","-p:InformationalVersion=$display","-p:AssemblyVersion=$version.0","-p:FileVersion=$version.0")
Push-Location $root
try {
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    Invoke-DotnetBuildStep test tests/Cyph3rfall.Tests -c Release @versions
    Invoke-DotnetBuildStep publish src/Cyph3rfall -c Release -r win-x64 --self-contained true @versions `
        '-p:PublishSingleFile=true' '-p:IncludeNativeLibrariesForSelfExtract=true' `
        '-p:EnableCompressionInSingleFile=true' -o "$work\publish"
    Copy-Item -LiteralPath "$work\publish\Cyph3rfall.exe" -Destination $saver
    if ((Get-Item -LiteralPath $saver).VersionInfo.FileVersion -ne "$version.0") {
        throw 'Unexpected file version on published screen saver.'
    }
    if (!$UnsignedTest) { Protect-ReleaseFile $saver }
    $saverHash = (Get-FileHash -LiteralPath $saver -Algorithm SHA256).Hash
    Invoke-DotnetBuildStep build installer/Cyph3rfall.wixproj -c Release '-t:Rebuild' `
        "-p:TestBuild=$($UnsignedTest.IsPresent.ToString().ToLowerInvariant())" "-p:SaverPath=$saver" "-p:MsiVersion=$version" "-p:OutputPath=$stage" '-p:InstallerPlatform=x64'
    if (!(Test-Path -LiteralPath $msi -PathType Leaf)) { throw 'No MSI produced.' }
    if (!$UnsignedTest) { Protect-ReleaseFile $msi }

    # Compare what Windows Installer actually extracts with the verified input.
    $image = Join-Path $work 'image'
    $log = Join-Path $work 'extract.log'
    $arguments = '/a "{0}" /qn /norestart TARGETDIR="{1}" /L*v "{2}"' -f $msi,$image,$log
    $result = Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList $arguments -Wait -PassThru
    if ($result.ExitCode -ne 0) { throw "Administrative extraction failed. See $log" }
    $files = @(Get-ChildItem -LiteralPath $image -Recurse -File | Where-Object FullName -ne "$image\Cyph3rfall.msi")
    if ($files.Count -ne 1 -or $files[0].Name -ne 'Cyph3rfall.scr' -or
        (Get-FileHash -LiteralPath $files[0].FullName -Algorithm SHA256).Hash -ne $saverHash) {
        throw 'MSI payload does not match the screen saver.'
    }
    $suffix = if ($UnsignedTest) { '-UNSIGNED-TEST' } else { '' }
    $name = "Cyph3rfall-Windows-$display-x64$suffix.msi"
    $out = Join-Path $work 'output'
    New-Item -ItemType Directory -Path $out | Out-Null
    $hash = (Get-FileHash -LiteralPath $msi -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$out\SHA256SUMS.txt" -Value "$hash  $name" -Encoding ASCII
    Move-Item -LiteralPath $msi -Destination "$out\$name"
    if (!$UnsignedTest) {
        # Signing changes both digests. Keep a pinned audit outside the public output.
        & "$PSScriptRoot\New-CandidateAudit.ps1" -Directory "$work\audit" -MsiHash $hash -SaverHash $saverHash
    }
    Write-Host "$kind build verified in $out"
} finally { Pop-Location }
