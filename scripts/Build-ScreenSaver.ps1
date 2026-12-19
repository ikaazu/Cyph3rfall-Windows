$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    dotnet test tests/Cyph3rfall.Tests -c Release
    if ($LASTEXITCODE) { throw 'Tests failed' }
    dotnet publish src/Cyph3rfall -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -o artifacts/publish/saver
    if ($LASTEXITCODE) { throw 'Publish failed' }
    New-Item -ItemType Directory -Force artifacts/saver | Out-Null
    Copy-Item artifacts/publish/saver/Cyph3rfall.exe artifacts/saver/Cyph3rfall.scr -Force
    Copy-Item distribution/* artifacts/saver -Force
    Compress-Archive -Path artifacts/saver/* -DestinationPath artifacts/Cyph3rfall-Windows-1.0-Unsigned-x64.zip -Force
} finally { Pop-Location }
