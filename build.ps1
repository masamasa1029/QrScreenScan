# Publish QrScreenScan as single-file exes in two forms:
# - publish\QrScreenScan.exe    self-contained (runtime included, ~50MB)
# - publish-fd\QrScreenScan.exe framework-dependent (~0.8MB, needs the
#   .NET 10 Desktop Runtime on the machine that runs it)
# ASCII only: Windows PowerShell 5.1 misreads UTF-8 without BOM.
$ErrorActionPreference = "Stop"

dotnet publish `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o publish
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# Single-file compression is only supported for self-contained publish.
dotnet publish `
    -c Release `
    -r win-x64 `
    --self-contained false `
    -p:PublishSingleFile=true `
    -o publish-fd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Created publish\QrScreenScan.exe and publish-fd\QrScreenScan.exe"
