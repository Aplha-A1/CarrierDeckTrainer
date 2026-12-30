# Offline state tests. Only the in-memory stand-in in FlightTests.cs supplies Game services.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $root 'build\flight-tests'
$null = New-Item -Path $dir -ItemType Directory -Force
$source = [IO.File]::ReadAllText((Join-Path $root 'src\Operations.cs'))
$match = [regex]::Matches($source,'(?ms)^    internal static class Pacing\b.*?^    \}[ \t]*\r?$')
if ($match.Count -ne 1) { throw 'Missing production Pacing class' }
$pacing = Join-Path $dir 'Pacing.cs'
[IO.File]::WriteAllText($pacing,"using System; namespace CarrierDeckTrainer {`n"+$match[0].Value+"`n}",[Text.Encoding]::UTF8)
$files = @($pacing,(Join-Path $root 'src\Flight.cs'),(Join-Path $PSScriptRoot 'FlightProbe.cs'),(Join-Path $PSScriptRoot 'FlightTests.cs'))
foreach ($file in $files) {
    if ([IO.File]::ReadAllText($file) -match '\b(DllImport|extern|unsafe|System.Diagnostics|OpenProcess)\b') {throw "Non-test dependency in $file"}
}
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $dir 'FlightTests.exe'
& $compiler /nologo /codepage:65001 /target:exe /platform:x64 /optimize+ /warn:4 "/out:$exe" @files
if ($LASTEXITCODE -ne 0) {throw 'Flight test compilation failed'}
& $exe
if ($LASTEXITCODE -ne 0) {throw 'Failed offline flight assertions'}
