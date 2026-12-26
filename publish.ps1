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

# Same format as sha256sum, so "sha256sum -c SHA256SUMS.txt" can check it.
$sums = Get-ChildItem $dist -Filter *.exe | ForEach-Object {
    "{0}  {1}`n" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name
}
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), -join $sums)
$sums
