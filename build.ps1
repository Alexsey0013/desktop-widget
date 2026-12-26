# Сборка и проверки: build – собрать, test – прогнать тесты, publish – готовая программа в папке app.
param([ValidateSet('build', 'test', 'publish')][string]$Do = 'build')
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
# Свои пути к .NET и кэшу, если они нужны.
if (Test-Path "$PSScriptRoot\build.local.ps1") { . "$PSScriptRoot\build.local.ps1" }
$dotnet = if ($env:DOTNET_ROOT -and (Test-Path "$env:DOTNET_ROOT\dotnet.exe")) { "$env:DOTNET_ROOT\dotnet.exe" } else { 'dotnet' }
if (-not (Get-Command $dotnet -ErrorAction Ignore)) { 'Нужен .NET SDK 10: https://dotnet.microsoft.com/download'; exit 1 }
Push-Location $PSScriptRoot
try {
    switch ($Do) {
        'build' { & $dotnet build Widget.slnx -c Release -v q }
        'test' { & $dotnet run --project tests\Widget.Core.Tests -c Release }
        # Настройки и темы лежат в app\data, сборка их не трогает.
        'publish' { & $dotnet publish src\Widget.App -c Release -r win-x64 --self-contained -o app -v q }
    }
    exit $LASTEXITCODE
} finally { Pop-Location }
