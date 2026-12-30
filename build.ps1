param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$compiler = "$fw\csc.exe"
$common = @('/nologo','/codepage:65001','/platform:x64','/optimize+','/debug-','/warn:4',"/lib:$fw\WPF",'/r:System.Xaml.dll,WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Core.dll')
New-Item -ItemType Directory -Force -Path build,release | Out-Null
$program = 'release\CarrierDeckTrainer.exe'
& $compiler $common /target:winexe /win32manifest:src\app.manifest /win32icon:src\Trainer.ico /resource:src\Window.xaml,Window.xaml "/out:$program" src\*.cs
if($LASTEXITCODE){throw "编译失败，请先退出正在运行的修改器。"}
Get-FileHash $program | Format-List
if($Test){
    & $compiler $common /out:build\RulesTests.exe src\Game.cs src\Model.cs src\Changes.cs src\Operations.cs src\Session.cs src\Ground.cs src\Texts.cs src\DeckRepair.cs src\Flight.cs tests\RulesTests.cs
    if($LASTEXITCODE){throw '计时测试编译失败'}
    & .\build\RulesTests.exe
    if($LASTEXITCODE){throw '计时测试失败'}
    & $compiler $common /out:build\PreferencesTests.exe src\Preferences.cs src\Texts.cs src\UiText.cs tests\PreferencesTests.cs
    if($LASTEXITCODE){throw '配置测试编译失败'}
    & .\build\PreferencesTests.exe
    if($LASTEXITCODE){throw '配置测试失败'}
    & .\tests\TestGround.ps1
    if($LASTEXITCODE){throw '地勤测试失败'}
    & .\tests\TestDeckRepair.ps1
    if($LASTEXITCODE){throw '损管测试失败'}
    & .\tests\TestFlight.ps1
    if($LASTEXITCODE){throw '起降测试失败'}
    & .\tests\TestDashboard.ps1
    if($LASTEXITCODE){throw '界面测试失败'}
}
