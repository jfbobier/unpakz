# One native Windows toolchain for the DLL, CLI tests and C++ tests.
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Split-Path $PSScriptRoot -Parent)
try {
    . .\scripts\winenv.ps1
    $b = 'native\build-msvc'
    cmake -S native -B $b -G Ninja -DCMAKE_BUILD_TYPE=Release
    if ($LASTEXITCODE) { throw "CMake configure failed ($LASTEXITCODE)" }
    cmake --build $b --parallel 8
    if ($LASTEXITCODE) { throw "Native build failed ($LASTEXITCODE)" }
    ctest --test-dir $b --output-on-failure --no-tests=error --timeout 600
    if ($LASTEXITCODE) { throw "Native tests failed ($LASTEXITCODE)" }
    Write-Host 'NATIVE-PASS'
} finally { Pop-Location }
