# Offline only. No game, trainer executable, runtime bridge, or saved settings required.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $root 'build\deck-tests'
$null = New-Item -ItemType Directory -Path $dir -Force
$code = [IO.File]::ReadAllText((Join-Path $root 'src\Operations.cs'))
$pacing = [regex]::Matches($code, '(?ms)^    internal static class Pacing\b.*?^    \}[ \t]*\r?$')
if ($pacing.Count -ne 1) { throw 'Cannot isolate the production Pacing class.' }
$source = Join-Path $dir 'Pacing.cs'
[IO.File]::WriteAllText($source, "using System; namespace CarrierDeckTrainer {`n" + $pacing[0].Value + "`n}", [Text.Encoding]::UTF8)
$files = @($source, (Join-Path $root 'src\DeckRepair.cs'), (Join-Path $PSScriptRoot 'DeckProbe.cs'), (Join-Path $PSScriptRoot 'DeckRepairTests.cs'))
foreach ($file in $files) {
    if ([IO.File]::ReadAllText($file) -match '\b(DllImport|extern|unsafe|Process)\b') { throw "Unexpected dependency in $file" }
}
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $dir 'DeckRepairTests.exe'
& $compiler /nologo /codepage:65001 /target:exe /platform:x64 /optimize+ /warn:4 "/out:$exe" @files
if ($LASTEXITCODE -ne 0) { throw 'Deck repair offline compilation failed.' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'Deck repair offline assertions failed.' }
