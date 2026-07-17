$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $root
try {
    dotnet run --project .\src\Playroma.Sound.WinForms -c Release -- $args
}
finally {
    Pop-Location
}
