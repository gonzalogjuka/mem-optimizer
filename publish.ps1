# Builds self-contained single-file executables for Windows x64 into .\dist.
# End users do not need .NET installed.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$dist = Join-Path $PSScriptRoot 'dist'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }

dotnet test --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Tests failed; not publishing.' }

foreach ($project in 'src/MemOptimizer.Cli', 'src/MemOptimizer.Gui') {
    dotnet publish $project -c Release -r win-x64 --self-contained true -o $dist --nologo -v q `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none
    if ($LASTEXITCODE -ne 0) { throw "Publish failed: $project" }
}

Get-ChildItem $dist -Filter *.exe | ForEach-Object {
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
    "{0,-22} {1,8:N1} MB  SHA256 {2}" -f $_.Name, ($_.Length / 1MB), $hash
} | Tee-Object (Join-Path $dist 'SHA256SUMS.txt')
