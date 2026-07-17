$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$output = Join-Path $root "GeneratedExamples"
Push-Location $root
try {
    dotnet run --project .\src\Playroma.Sound.Demo -c Release -- $output
    dotnet run --project .\src\Playroma.Sound.Dsp.Demo -c Release -- $output
    dotnet run --project .\src\Playroma.Sound.Graph.Demo -c Release -- $output
    dotnet run --project .\src\Playroma.Sound.Generators.Demo -c Release -- $output
    dotnet run --project .\src\Playroma.Sound.Streaming.Demo -c Release -- $output
}
finally {
    Pop-Location
}
