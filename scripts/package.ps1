# Build from a Windows checkout. Supply -MakeNSIS for the optional setup executable.
param([string]$MakeNSIS, [switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Split-Path $PSScriptRoot -Parent)
try {
    if (!$SkipBuild) { & .\harness.ps1 fast }
    $version = ([xml](Get-Content -Raw Directory.Build.props)).Project.PropertyGroup[0].Version
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Unexpected release version $version" }
    $artifacts = New-Item -Path artifacts -ItemType Directory -Force
    $staging = Join-Path $artifacts.FullName ('stage-' + [guid]::NewGuid().ToString('N'))
    $outputs = @()
    foreach ($kind in 'App','Cli') {
        $target = New-Item -ItemType Directory -Path "$staging\$kind" -Force
        $src = "bin-win\Unpakz.$kind\x64\Release\net48"
        $exe = if ($kind -eq 'App') {'ZipCurrent.exe'} else {'zipcurrent-cli.exe'}
        foreach ($file in $exe,"$exe.config",'Unpakz.Interop.dll','unpakz_native.dll') {
            Copy-Item -LiteralPath "$src\$file" -Destination $target
        }
        if ($kind -eq 'App') {
            Copy-Item -LiteralPath "$src\Unpakz.Presentation.dll","$src\Unpakz.Windows.dll" -Destination $target
        }
        # Translations: one satellite assembly per translated assembly and language (English is built into the main assemblies).
        $translated = if ($kind -eq 'App') {'ZipCurrent','Unpakz.Presentation','Unpakz.Interop'} else {'zipcurrent-cli','Unpakz.Interop'}
        foreach ($culture in 'fr','es','de','pt','zh-Hans') {
            $folder = New-Item -ItemType Directory -Path "$target\$culture" -Force
            foreach ($name in $translated) { Copy-Item -LiteralPath "$src\$culture\$name.resources.dll" -Destination $folder }
        }
        Copy-Item -LiteralPath 'LICENSE','docs\THIRD-PARTY.md' -Destination $target
        Copy-Item -LiteralPath 'third_party\libarchive\COPYING' -Destination "$target\LICENSE-libarchive.txt"
        Copy-Item -LiteralPath 'third_party\zlib-ng\LICENSE.md' -Destination "$target\LICENSE-zlib-ng.txt"
        $zip = Join-Path $artifacts.FullName "ZipCurrent-$version-$kind-win-x64.zip"
        Compress-Archive -Force -Path "$target\*" -DestinationPath $zip
        $outputs += $zip
    }
    if ($MakeNSIS) {
        # Generate the all-users registrations from the same plan that the portable app tests use.
        [void][Reflection.Assembly]::LoadFrom("$staging\App\Unpakz.Interop.dll")
        $placeholder = 'C:\ZipCurrentPlaceholder\ZipCurrent.exe'
        $plan = [Unpakz.Interop.FileAssociationPlan]::Build($placeholder)
        $lines = foreach ($write in $plan.Writes) {
            $value = $write.Value.Replace($placeholder,'$INSTDIR\ZipCurrent.exe')
            "WriteRegStr SHCTX '`${REGBASE}$($write.Key)' '$($write.Name)' '$value'"
        }
        $lines | Set-Content -LiteralPath "$staging\associations.nsh" -Encoding ASCII
        $setup = Join-Path $artifacts.FullName "ZipCurrent-$version-Setup-x64.exe"
        & $MakeNSIS /V2 /WX "/DSTAGE=$staging" "/DVERSION=$version" "/DOUTPUT=$setup" scripts\installer.nsi
        if ($LASTEXITCODE -or !(Test-Path -LiteralPath $setup)) { throw 'NSIS failed' }
        $outputs += $setup
        Set-Content -LiteralPath 'artifacts\last-stage.txt' -Value $staging -Encoding UTF8
    }
    Get-FileHash -LiteralPath $outputs -Algorithm SHA256 | ForEach-Object {
        $_.Hash.ToLowerInvariant() + "  " + (Split-Path $_.Path -Leaf)
    } | Set-Content -LiteralPath 'artifacts\SHA256SUMS.txt' -Encoding ASCII
    Get-Content -LiteralPath 'artifacts\SHA256SUMS.txt'
} finally { Pop-Location }
