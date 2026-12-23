[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = Join-Path (Split-Path $csc) 'WPF'
if (!(Test-Path -LiteralPath $csc)) { throw 'Windows .NET Framework C# compiler not found.' }
$outDir=Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
$out=Join-Path $outDir 'AntigravityTextDrag.exe'
& $csc /nologo /target:winexe /platform:x64 /codepage:65001 "/win32icon:$(Join-Path $PSScriptRoot 'assets\app.ico')" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "/reference:$wpf\UIAutomationClient.dll" "/reference:$wpf\UIAutomationTypes.dll" "/reference:$wpf\WindowsBase.dll" "/out:$out" (Join-Path $PSScriptRoot 'src\AntigravityTextDrag.cs') (Join-Path $PSScriptRoot 'src\DropRecovery.cs') (Join-Path $PSScriptRoot 'src\Startup.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
$test=Start-Process -FilePath $out -ArgumentList '--self-test' -Wait -PassThru -WindowStyle Hidden
if ($test.ExitCode -ne 0) { throw "Self-test failed: $($test.ExitCode)" }
Write-Output "Self-test passed: $out"
