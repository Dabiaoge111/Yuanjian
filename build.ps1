param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fx 'csc.exe'
if (!(Test-Path $csc)) { throw 'Requires x64 Windows with .NET Framework 4.8.' }
$release = 'dist'
New-Item -ItemType Directory -Force -Path build,$release | Out-Null
function Invoke-ProjectCompiler([string[]]$Arguments) {
    & $csc /nologo /utf8output /codepage:65001 /langversion:5 /optimize+ /platform:x64 @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Compiler exit $LASTEXITCODE" }
}
$common = @('/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Security.dll','/r:System.Web.Extensions.dll','/r:System.Runtime.Serialization.dll','/r:System.Xaml.dll','/r:System.Xml.Linq.dll')
foreach ($lib in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes','UIAutomationClient','UIAutomationProvider') {
    $common += "/r:$fx\WPF\$lib.dll"
}
Invoke-ProjectCompiler @('/out:build\Icon.exe','/r:System.Drawing.dll','tools\Icon.cs')
& .\build\Icon.exe
if ($LASTEXITCODE -ne 0) { throw 'icon failed' }
$sources = @(Get-ChildItem src -Recurse -File -Filter *.cs | ForEach-Object FullName)
$win = @('/target:winexe','/win32icon:build\yuanjian.ico','/win32manifest:tools\app.manifest')
Invoke-ProjectCompiler ($common + $win + @("/out:$release\Yuanjian.exe",'/main:Yuanjian.Program') + $sources)
if ($Test) {
    foreach ($unit in 'CaptureChecks','StorageChecks','RevisitChecks') {
        Invoke-ProjectCompiler ($common + @('/define:JOURNAL_TEST;CAPTURE_CHECKS;REVISIT_TEST',"/out:build\$unit.exe","/main:Yuanjian.$unit",'/win32manifest:tools\app.manifest') + $sources)
        & ".\build\$unit.exe"
        if ($LASTEXITCODE -ne 0) { throw "$unit failed $LASTEXITCODE" }
    }
}
