$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Path 'tests\bin' -Force | Out-Null
    & $compiler /nologo /platform:x64 /out:tests\bin\IndicatorFlagsTests.exe probe\IndicatorFlagsTests.cs src\IndicatorFlags.cs
    if ($LASTEXITCODE -ne 0) { throw 'Flag test build failed' }
    & .\tests\bin\IndicatorFlagsTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Flag tests failed' }
    & $compiler /nologo /platform:x64 /target:exe /main:LifecycleTests /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:tests\bin\LifecycleTests.exe tests\LifecycleTests.cs tests\FakeNative.cs src\KeyboardIndicators.cs src\IndicatorFlags.cs src\Program.cs
    if ($LASTEXITCODE -ne 0) { throw 'Lifecycle test build failed' }
    & .\tests\bin\LifecycleTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Lifecycle tests failed' }
} finally { Pop-Location }
