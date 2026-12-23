# Optional per-user installation of v1.1.0 using official Antigravity CLI.
[CmdletBinding()]
param([switch]$PrepareOnly,[string]$Destination = (Join-Path $env:LOCALAPPDATA 'AntigravityTextDrag\versions\1.1.0'))
$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
$destinationFull = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $destinationFull) { throw "Destination already exists: $destinationFull. Nothing was overwritten." }
$agy = Get-Command agy -ErrorAction SilentlyContinue
if ($agy) { $agyPath = $agy.Source } else { $agyPath = Join-Path $env:LOCALAPPDATA 'agy\bin\agy.exe' }
if (!(Test-Path -LiteralPath $agyPath)) { throw 'Install the official Antigravity CLI first.' }
$installed = Join-Path $HOME '.gemini\config\plugins\windows-text-drag'
if (!$PrepareOnly -and (Test-Path -LiteralPath $installed)) { throw 'windows-text-drag is already installed. Nothing was overwritten.' }
if (!$PrepareOnly) {
  $list = & $agyPath plugin list --json
  if ($LASTEXITCODE -ne 0) { throw 'Unable to verify existing plugins.' }
  if (($list | ConvertFrom-Json) | Where-Object name -eq 'windows-text-drag') { throw 'windows-text-drag is already installed. Nothing was overwritten.' }
  if (Get-Process AntigravityTextDrag -ErrorAction SilentlyContinue) { throw 'Exit the existing tray helper first.' }
}
$binary = Join-Path $source 'bin\AntigravityTextDrag.exe'
if (!(Test-Path -LiteralPath $binary)) { throw 'The bundled executable is missing; restore the bin directory.' }
$sha = (Get-Content -LiteralPath (Join-Path $source 'SHA256SUMS.txt') -TotalCount 1).Split(' ')[0]
if ((Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash -ne $sha) { throw 'Executable checksum mismatch.' }
New-Item -ItemType Directory -Path $destinationFull | Out-Null
$exe = Join-Path $destinationFull 'AntigravityTextDrag.exe'
Copy-Item -LiteralPath $binary -Destination $exe
Copy-Item -LiteralPath (Join-Path $source 'plugin-template') -Destination (Join-Path $destinationFull 'plugin') -Recurse
$plugin = Join-Path $destinationFull 'plugin'
$sidecarPath = Join-Path $plugin 'sidecars\text-drag\sidecar.template.json'
$manifest = Get-Content -LiteralPath $sidecarPath -Raw -Encoding UTF8 | ConvertFrom-Json
$manifest.command = $exe
$utf8 = New-Object Text.UTF8Encoding($false)
[IO.File]::WriteAllText((Join-Path $plugin 'sidecars\text-drag\sidecar.json'), ($manifest | ConvertTo-Json -Depth 5), $utf8)
Remove-Item -LiteralPath $sidecarPath
& $agyPath plugin validate $plugin
if ($LASTEXITCODE -ne 0) { throw 'Plugin validation failed; nothing was installed into Antigravity.' }
if ($PrepareOnly) { Write-Output "Prepared and validated: $plugin"; return }
& $agyPath plugin install $plugin
if ($LASTEXITCODE -ne 0) { throw 'Plugin install failed. Check the CLI output.' }
Write-Output 'Installed windows-text-drag. Open Antigravity to load the sidecar, or enable it using the Plugins page.'
