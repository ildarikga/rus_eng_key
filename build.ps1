$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$projectRoot = $PSScriptRoot
New-Item -ItemType Directory -Path (Join-Path $projectRoot 'dist') -Force | Out-Null
$sources = @('src\Native.cs','src\KeyboardIndicators.cs','src\Program.cs','src\IndicatorFlags.cs') | ForEach-Object { Join-Path $projectRoot $_ }
& $compiler /nologo /platform:x64 /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$projectRoot\dist\RusEngKey.exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Write-Output (Join-Path $projectRoot 'dist\RusEngKey.exe')
