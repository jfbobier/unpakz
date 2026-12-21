# Locate VS 2026 Community, Professional, Enterprise or the standalone Build Tools.
$locator = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (!(Test-Path -LiteralPath $locator)) { throw 'Install Visual Studio 2026 Build Tools with Desktop development with C++.' }
$vs = & $locator -latest -products '*' -version '[18.0,19.0)' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 Microsoft.VisualStudio.Component.VC.CMake.Project -property installationPath
if (!$vs) { throw 'Install the VS 2026 x64 C++ tools, Windows SDK and C++ CMake tools for Windows.' }
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
$vars = & $env:ComSpec /d /c "`"$vcvars`" >nul && set"
if ($LASTEXITCODE) { throw 'vcvars64 failed' }
foreach ($line in $vars) {
    if ($line -match '^([^=]+)=(.*)$') { Set-Item -LiteralPath "Env:$($Matches[1])" -Value $Matches[2] }
}
$cmakeTools = Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake'
$env:PATH = "$cmakeTools\CMake\bin;$cmakeTools\Ninja;$env:PATH"
if ($env:VisualStudioVersion -notlike '18.*' -or $env:VSCMD_ARG_TGT_ARCH -ne 'x64') { throw 'Expected a VS 2026 x64 toolchain.' }
Write-Host "Visual Studio $env:VisualStudioVersion, MSVC $env:VCToolsVersion, SDK $env:WindowsSDKVersion"
