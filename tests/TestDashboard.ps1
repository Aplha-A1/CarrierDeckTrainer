param([switch]$Preview)
$ErrorActionPreference = 'Stop'
$base = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
Push-Location -LiteralPath (Join-Path $PSScriptRoot '..')
try {
    $null = New-Item -ItemType Directory -Force -Path build\ui
    & "$base\csc.exe" /nologo /codepage:65001 /target:exe /platform:x64 /out:build\ui\DashboardTests.exe /win32icon:src\Trainer.ico `
        /resource:src\Window.xaml,Window.xaml /reference:"$base\WPF\PresentationCore.dll" `
        /reference:"$base\WPF\PresentationFramework.dll" /reference:"$base\WPF\WindowsBase.dll" `
        /reference:System.Xaml.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
        src\Texts.cs src\UiText.cs src\Window.cs src\Preferences.cs tests\DashboardTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Dashboard test compilation failed.' }
    if ($Preview) { & .\build\ui\DashboardTests.exe --preview }
    else { & .\build\ui\DashboardTests.exe }
    if ($LASTEXITCODE -ne 0) { throw 'Dashboard test failed.' }
}
finally { Pop-Location }
