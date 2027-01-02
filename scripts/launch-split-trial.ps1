param([string]$Build = (Join-Path $PSScriptRoot '../BuildSplit/VURST.exe'))
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Build).Path
$trialDir=Join-Path ([IO.Path]::GetTempPath()) ("VURST-split-trial-"+[guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $trialDir | Out-Null
$settings=Join-Path $trialDir 'studio-settings.json'
Write-Output "Trial settings: $settings"
Start-Process -FilePath $exe -ArgumentList @('-vurst-settings-file',"`"$settings`"") -WindowStyle Normal
