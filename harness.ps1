# Windows x64. Run from a Windows checkout, with no WSL dependency.
param([ValidateSet('fast','native')][string]$Mode = 'fast')
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $env:DOTNET_NOLOGO = '1'
    & .\scripts\native-win.ps1
    if ($Mode -eq 'fast') {
        foreach ($p in 'src\Unpakz.App','src\Unpakz.Cli','tests\Unpakz.Interop.Tests','tests\Unpakz.Windows.Tests') {
            dotnet build $p -c Release -p:Platform=x64 -warnaserror -v minimal
            if ($LASTEXITCODE) { throw "Build failed for $p" }
        }
        foreach ($p in 'tests\Unpakz.Interop.Tests','tests\Unpakz.Windows.Tests') {
            dotnet test $p -c Release -p:Platform=x64 --no-build -v minimal
            if ($LASTEXITCODE) { throw "Tests failed for $p" }
        }
    }
} finally { Pop-Location }
