# Offline only. Compile two production classes with the in-memory Game in GroundTests.cs.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $root 'build\test-ground'
$null = New-Item -ItemType Directory -Path $dir -Force

function Read-TestClass([string]$file, [string]$declaration) {
    $text = [IO.File]::ReadAllText((Join-Path $root $file))
    # Current sources have top-level classes indented by four spaces.
    $pattern = '(?ms)^    ' + [regex]::Escape($declaration) + '\b.*?^    \}[ \t]*\r?$'
    $parts = [regex]::Matches($text, $pattern)
    if ($parts.Count -ne 1 -or $parts[0].Value -match '\b(DllImport|extern|unsafe|Process)\b') {
        throw "Cannot isolate $declaration in $file for the offline test."
    }
    $parts[0].Value
}

$pacing = Read-TestClass 'src\Operations.cs' 'internal static class Pacing'
$crew = Read-TestClass 'src\Ground.cs' 'internal sealed class GroundCrew'
$subject = Join-Path $dir 'Subject.cs'
[IO.File]::WriteAllText($subject, @"
using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
namespace CarrierDeckTrainer
{
$pacing
$crew
}
"@, [Text.Encoding]::UTF8)
$exe = Join-Path $dir 'GroundTests.exe'
$tests = Join-Path $PSScriptRoot 'GroundTests.cs'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /codepage:65001 /target:exe /platform:x64 /optimize+ /warn:4 "/out:$exe" $subject $tests
if ($LASTEXITCODE -ne 0) { throw 'Ground crew offline tests failed to compile.' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'Ground crew offline assertions failed.' }
