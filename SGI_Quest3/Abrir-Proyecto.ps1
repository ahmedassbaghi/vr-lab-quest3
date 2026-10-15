$ErrorActionPreference = 'Stop'
$editor = 'C:\Program Files\Unity\Hub\Editor\6000.5.0f1\Editor\Unity.exe'
if (!(Test-Path -LiteralPath $editor)) { throw 'Unity 6000.5.0f1 no esta instalado.' }
$certificates = Join-Path $env:LOCALAPPDATA 'Unity\config\windows-trusted-cas.pem'
if (Test-Path -LiteralPath $certificates) { $env:NODE_EXTRA_CA_CERTS = $certificates }
Start-Process -FilePath $editor -ArgumentList ('-projectPath "' + $PSScriptRoot + '"')
