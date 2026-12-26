# Builds single-file executables for Windows x64 into .\dist, each in two editions:
#   full: includes .NET, runs on any PC.   lite: tiny, needs the .NET 8 Desktop Runtime.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$dist = Join-Path $PSScriptRoot 'dist'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }

dotnet test --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Tests failed; not publishing.' }

foreach ($project in 'src/MemOptimizer.Cli', 'src/MemOptimizer.Gui') {
    foreach ($full in $true, $false) {
        $out = if ($full) { $dist } else { Join-Path $dist 'lite' }
        # Compression only exists for the edition that includes .NET.
        dotnet publish $project -c Release -r win-x64 --self-contained $full -o $out --nologo -v q `
            -p:PublishSingleFile=true `
            -p:IncludeNativeLibrariesForSelfExtract=$full `
            -p:EnableCompressionInSingleFile=$full `
            -p:DebugType=none
        if ($LASTEXITCODE -ne 0) { throw "Publish failed: $project (full: $full)" }
    }
}
Get-ChildItem (Join-Path $dist 'lite') -Filter *.exe | ForEach-Object {
    Move-Item $_.FullName (Join-Path $dist ($_.BaseName + '-lite.exe'))
}
Remove-Item (Join-Path $dist 'lite') -Recurse -Force

# Same format as sha256sum, so "sha256sum -c SHA256SUMS.txt" can check it.
$sums = Get-ChildItem $dist -Filter *.exe | ForEach-Object {
    "{0}  {1}`n" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name
}
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), -join $sums)
$sums
