param([ValidateSet("app","test","inspect","demo")][string]$Mode = "app")
$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot
$fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$refs = @("WindowsBase","UIAutomationClient","UIAutomationTypes","PresentationCore","PresentationFramework") | ForEach-Object {"/reference:$fx\WPF\$_.dll"}
$common = @("/nologo","/utf8output","/codepage:65001","/platform:x64","/optimize+","/warn:4","/target:winexe","/reference:System.Xaml.dll","/reference:System.Core.dll","/reference:System.dll","/reference:System.Drawing.dll","/reference:System.Windows.Forms.dll") + $refs
if (!(Test-Path build)) { New-Item -ItemType Directory -Path build | Out-Null }
if ($Mode -eq 'inspect') {
    & "$fx\csc.exe" @common /out:build\Inspect.exe src\Desktop.cs src\Logic.cs src\Contacts.cs src\Batch.cs src\AccountPage.cs tests\Inspect.cs
} else {
    if (!(Test-Path src\icon.ico)) {
        & "$fx\csc.exe" /nologo /out:build\Icon.exe /reference:System.Drawing.dll tests\Icon.cs
        if ($LASTEXITCODE -ne 0) { throw "Icon compiler failed." }
        & .\build\Icon.exe
    }
    $app = -join ([char[]](0x5FAE,0x4FE1,0x53D6,0x5173,0x52A9,0x624B))
    $dest = "$app.exe"
    $extra = @("/resource:src\Main.xaml,Main.xaml","/win32manifest:src\app.manifest","/win32icon:src\icon.ico")
    if ($Mode -eq 'test') {
        $dest = 'build\Tests.exe'
        $common = $common -replace "/target:winexe", "/target:exe"
        $extra += @("/main:Garden.Tests")
        $testSource = "tests\Tests.cs"
    } elseif ($Mode -eq 'demo') {
        $dest = 'build\Preview.exe'
        $extra += "/define:PREVIEW"
    }
    & "$fx\csc.exe" @common @extra "/out:$dest" src\*.cs $testSource
}
if ($LASTEXITCODE -ne 0) { throw "C# compilation failed." }
if ($Mode -eq "test") {
    & .\build\Tests.exe
    if ($LASTEXITCODE -ne 0) { throw "Test failure." }
}
