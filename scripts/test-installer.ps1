# Test the same payload, generated commands, associations and uninstall section without changing machine defaults.
param([Parameter(Mandatory)][string]$MakeNSIS)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Split-Path $PSScriptRoot -Parent)
$id = [guid]::NewGuid().ToString('N')
$prefix = "Software\ZipCurrentInstallerTests\$id"
$stage = (Get-Content -LiteralPath artifacts\last-stage.txt -Raw).Trim()
$folder = Join-Path $stage "ZipCurrent Test $id"
$exe = Join-Path $folder 'ZipCurrent.exe'
$root = [Microsoft.Win32.Registry]::CurrentUser
function Read-TestValue([string]$Key, [string]$Name) {
    $reg = $root.OpenSubKey("$prefix\$Key")
    if ($null -eq $reg) { return $null }
    try { return $reg.GetValue($Name) } finally { $reg.Dispose() }
}
function Assert-TestValue([string]$Key, [string]$Name, [string]$Expected) {
    $value = Read-TestValue $Key $Name
    if ($null -eq $value -or $value -cne $Expected) { throw "Unexpected value for $Key ($Name) [$value] expected [$Expected]" }
}
function Assert-OpenCommand([string]$Key, [string]$Expected) {
    if (-not ('ZipCurrentShellTest' -as [type])) {
        Add-Type -TypeDefinition @'
using System.Runtime.InteropServices;
public static class ZipCurrentShellTest {
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern int AssocQueryStringByKeyW(uint flags, uint str,
        Microsoft.Win32.SafeHandles.SafeRegistryHandle key, string verb,
        System.Text.StringBuilder output, ref uint length);
}
'@
    }
    $reg = $root.OpenSubKey("$prefix\Software\Classes\$Key")
    if ($null -eq $reg) { throw "Missing Shell registration for $Key" }
    try {
        $result = New-Object System.Text.StringBuilder 1024
        [uint32]$length = $result.Capacity
        # Resolve ASSOCSTR_COMMAND for the open verb against the isolated registration.
        $hr = [ZipCurrentShellTest]::AssocQueryStringByKeyW(0, 1, $reg.Handle, 'open', $result, [ref]$length)
        if ($hr -ne 0 -or $result.ToString() -cne $Expected) { throw "Windows resolved $Key to [$result] ($hr)" }
    } finally { $reg.Dispose() }
}
function Invoke-TestSetup([string]$Path) {
    $p = Start-Process -FilePath $Path -ArgumentList '/S' -PassThru -Wait -WindowStyle Hidden
    if ($p.ExitCode -ne 0) { throw "Setup exited $($p.ExitCode)" }
}
function Test-ArchiveArgument {
    # Successful startup holds the given volume open without sharing writes.
    $sample = Join-Path $stage "Open with $id.rar"
    Copy-Item -LiteralPath 'tests\fixtures\rar5-m5-solid.rar' -Destination $sample
    $app = Start-Process -FilePath $exe -ArgumentList ('"' + $sample + '"') -PassThru -WindowStyle Hidden
    try {
        if (!$app.WaitForInputIdle(15000) -or $app.HasExited) { throw 'ZipCurrent failed to start' }
        # The CLR can reach input idle before WinForms has opened the archive.
        $opened = $false
        for ($i = 0; $i -lt 100 -and !$app.HasExited; $i++) {
            try {
                $stream = [IO.File]::Open($sample, 'Open', 'Write', 'ReadWrite')
                $stream.Dispose()
            } catch [IO.IOException] {
                if (($_.Exception.HResult -band 0xffff) -ne 32) { throw }
                $opened = $true
                break
            }
            Start-Sleep -Milliseconds 100
        }
        if (!$opened -or $app.HasExited) { throw 'The archive with spaces in the name was not opened' }
        Write-Host "Open command verified after $i retries"
    } finally {
        if (!$app.HasExited) {
            if (!$app.CloseMainWindow() -or !$app.WaitForExit(5000)) { $app.Kill(); $app.WaitForExit() }
        }
        $app.Dispose()
    }
    $stream = [IO.File]::Open($sample, 'Open', 'Write', 'ReadWrite')
    $stream.Dispose()
}
try {
    if (Test-Path -LiteralPath $folder) { throw 'Expected a fresh test folder' }
    $setup = Join-Path $stage 'test-setup.exe'
    $version = ([xml](Get-Content -Raw Directory.Build.props)).Project.PropertyGroup[0].Version
    & $MakeNSIS /V2 /WX "/DSTAGE=$stage" "/DVERSION=$version" "/DOUTPUT=$setup" "/DTEST_ID=$id" scripts\installer.nsi
    if ($LASTEXITCODE) { throw 'Test installer compilation failed' }
    $prior = $root.CreateSubKey("$prefix\Software\Classes\.zip")
    $prior.SetValue('', 'Other.Default')
    $other = $prior.CreateSubKey('OpenWithProgids')
    $other.SetValue('Other.Reader', '')
    $other.Dispose()
    $prior.Dispose()
    Invoke-TestSetup $setup
    Invoke-TestSetup $setup
    $cmd = '"' + $exe + '" "%1"'
    Assert-TestValue 'Software\Classes\ZipCurrent.Archive\shell\open\command' '' $cmd
    Assert-TestValue 'Software\Classes\Applications\ZipCurrent.exe\shell\open\command' '' $cmd
    Assert-OpenCommand 'ZipCurrent.Archive' $cmd
    Assert-OpenCommand 'Applications\ZipCurrent.exe' $cmd
    Assert-TestValue 'Software\RegisteredApplications' 'ZipCurrent' 'Software\ZipCurrent\Capabilities'
    Assert-TestValue 'Software\Classes\.zip' '' 'Other.Default'
    foreach ($ext in '.zip','.rar','.tgz') {
        Assert-TestValue "Software\Classes\$ext\OpenWithProgids" 'ZipCurrent.Archive' ''
        Assert-TestValue 'Software\ZipCurrent\Capabilities\FileAssociations' $ext 'ZipCurrent.Archive'
        Assert-TestValue 'Software\Classes\Applications\ZipCurrent.exe\SupportedTypes' $ext ''
    }
    $arp = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\ZipCurrent'
    Assert-TestValue $arp 'UninstallString' ('"' + $folder + '\Uninstall.exe"')
    Assert-TestValue $arp 'QuietUninstallString' ('"' + $folder + '\Uninstall.exe" /S')
    Assert-TestValue $arp 'DisplayVersion' $version
    foreach ($part in 'App','Cli') {
        $partFolder = (Get-Item -LiteralPath "$stage\$part").FullName.TrimEnd('\')     # not $root: that is the registry key
        foreach ($file in Get-ChildItem -File -Recurse -LiteralPath $partFolder) {
            $relative = $file.FullName.Substring($partFolder.Length + 1)       # language folders included (fr\ZipCurrent.resources.dll...)
            if ((Get-FileHash -LiteralPath (Join-Path $folder $relative)).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) {
                throw "Installed file mismatch for $relative"
            }
        }
    }
    & "$folder\zipcurrent-cli.exe" t 'tests\fixtures\rar5-m5-solid.rar'
    if ($LASTEXITCODE) { throw 'Installed CLI could not test the RAR5 fixture' }
    Test-ArchiveArgument
    Invoke-TestSetup "$folder\Uninstall.exe"
    for ($i=0; $i -lt 50 -and (Test-Path -LiteralPath $folder); $i++) { Start-Sleep -Milliseconds 100 }
    if (Test-Path -LiteralPath $folder) { throw "Uninstall left files in $folder" }
    foreach ($ext in '.zip','.rar','.tgz') {
        if ($null -ne (Read-TestValue "Software\Classes\$ext\OpenWithProgids" 'ZipCurrent.Archive')) { throw "Left $ext association" }
    }
    if ($null -ne (Read-TestValue $arp 'UninstallString')) { throw 'Uninstall entry remained' }
    Assert-TestValue 'Software\Classes\.zip' '' 'Other.Default'
    Assert-TestValue 'Software\Classes\.zip\OpenWithProgids' 'Other.Reader' ''
    Write-Host 'INSTALLER-PASS (isolated install, reinstall, file hashes, Shell open commands, associations, GUI, CLI and uninstall)'
} finally {
    $root.DeleteSubKeyTree($prefix, $false)
    Pop-Location
}
