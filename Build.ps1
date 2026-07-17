$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $root
try {
    dotnet restore .\Playroma.Sound.sln
    dotnet build .\Playroma.Sound.sln -c Release --no-restore
    dotnet run --project .\tests\Playroma.Sound.SelfTests -c Release --no-build
    dotnet run --project .\tests\Playroma.Sound.Dsp.SelfTests -c Release --no-build
    dotnet run --project .\tests\Playroma.Sound.Graph.SelfTests -c Release --no-build
    dotnet run --project .\tests\Playroma.Sound.Generators.SelfTests -c Release --no-build
    dotnet run --project .\tests\Playroma.Sound.Streaming.SelfTests -c Release --no-build
    dotnet run --project .\tests\Playroma.Sound.NAudio.SelfTests -c Release --no-build
    dotnet run --project .\tests\Playroma.Sound.Analysis.SelfTests -c Release --no-build
    dotnet run --project .\tests\Playroma.Sound.Authoring.SelfTests -c Release --no-build
    dotnet run --project .\tests\Playroma.Sound.WinForms.SelfTests -c Release --no-build
}
finally {
    Pop-Location
}
