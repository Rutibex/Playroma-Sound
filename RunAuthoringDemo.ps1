param(
    [string]$Project = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $root
try {
    if ([string]::IsNullOrWhiteSpace($Project)) {
        dotnet run --project .\src\Playroma.Sound.Authoring.Demo -c Release -- .\content\PlayromaSoundExamples.playproject
    }
    else {
        dotnet run --project .\src\Playroma.Sound.Authoring.Demo -c Release -- $Project
    }
}
finally {
    Pop-Location
}
