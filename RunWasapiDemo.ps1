param(
    [int]$Seconds = 20,
    [string]$Device = "",
    [string]$Record = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$arguments = @("--seconds", $Seconds)
if ($Device) { $arguments += @("--device", $Device) }
if ($Record) { $arguments += @("--record", $Record) }
Push-Location $root
try {
    dotnet run --project .\src\Playroma.Sound.NAudio.Demo -c Release -- @arguments
}
finally {
    Pop-Location
}
