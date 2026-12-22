# Build from a Windows checkout. Supply -MakeNSIS for the optional setup executable.
param([string]$MakeNSIS, [switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

# Relative names inside a staging folder, with the '/' separator the ZIP format requires.
function Get-ZipNames([string]$Folder) {
    $base = (Get-Item -LiteralPath $Folder).FullName.TrimEnd('\')
    Get-ChildItem -LiteralPath $base -File -Recurse | ForEach-Object { $_.FullName.Substring($base.Length + 1).Replace('\', '/') } | Sort-Object
}

# Compress-Archive in Windows PowerShell 5.1 writes '\' into entry names (fr\ZipCurrent.resources.dll); unzip, 7-Zip and ZipCurrent's own
# path guard read that as part of a file name. Entries are written one by one with '/' instead.
function New-PortableZip([string]$Folder, [string]$Zip) {
    if (Test-Path -LiteralPath $Zip) { Remove-Item -LiteralPath $Zip }
    $base = (Get-Item -LiteralPath $Folder).FullName.TrimEnd('\')
    $archive = [IO.Compression.ZipFile]::Open($Zip, 'Create')
    try {
        foreach ($name in Get-ZipNames $Folder) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $base $name.Replace('/', '\')), $name, 'Optimal')
        }
    } finally { $archive.Dispose() }
}

# A portable ZIP holds exactly the staged files, every name with '/' separators.
function Assert-PortableZip([string]$Zip, [string]$Folder) {
    $archive = [IO.Compression.ZipFile]::OpenRead($Zip)
    try { $names = @($archive.Entries | ForEach-Object FullName | Sort-Object) } finally { $archive.Dispose() }
    $bad = @($names | Where-Object { $_.Contains('\') })
    if ($bad.Count) { throw "$Zip has entry names with '\': $($bad -join ', ')" }
    if (Compare-Object @(Get-ZipNames $Folder) $names) { throw "$Zip does not hold exactly the files of $Folder" }
}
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
        New-PortableZip $target $zip
        Assert-PortableZip $zip $target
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
