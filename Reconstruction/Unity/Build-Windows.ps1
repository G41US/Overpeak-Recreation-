param([string]$Editor="$env:ProgramFiles\Unity\Hub\Editor\6000.3.20f1\Editor\Unity.exe")
$ErrorActionPreference = "Stop"
if (!(Test-Path -LiteralPath $Editor)) { throw "Install Unity 6000.3.20f1 with Android support or specify -Editor with the full path to Unity.exe." }
if (Test-Path -LiteralPath "$PSScriptRoot\Assets\Patrol.unity") { Write-Host 'Building the existing scene.' }
$log = Join-Path $PSScriptRoot "Android.log"
$proc = Start-Process -FilePath $Editor -Wait -PassThru -ArgumentList "-batchmode -quit -buildTarget Android -projectPath `"$PSScriptRoot`" -executeMethod FlightProject.Android -logFile `"$log`""
if ($proc.ExitCode -ne 0 -or !(Test-Path "$PSScriptRoot\Build\DistrictPatrol.apk")) {throw "Build failed. See $log"}
Write-Host "$PSScriptRoot\Build\DistrictPatrol.apk"
