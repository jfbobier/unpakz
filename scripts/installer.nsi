Unicode true
ManifestDPIAware true
!define MUI_ICON "..\src\Unpakz.App\ZipCurrent.ico"
!define MUI_UNICON "..\src\Unpakz.App\ZipCurrent.ico"
!include "MUI2.nsh"
!include "x64.nsh"
Name "ZipCurrent"
OutFile "${OUTPUT}"
SetCompressor /SOLID zlib
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "ZipCurrent"
VIAddVersionKey "FileDescription" "ZipCurrent Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "Copyright 2026 Jean-Francois Bobier"
!ifdef TEST_ID
    RequestExecutionLevel user
    !define REGBASE "Software\ZipCurrentInstallerTests\${TEST_ID}\"
!else
    RequestExecutionLevel admin
    !define REGBASE ""
!endif
!define ARP "${REGBASE}Software\Microsoft\Windows\CurrentVersion\Uninstall\ZipCurrent"
!define MUI_WELCOMEPAGE_TEXT "Install ZipCurrent ${VERSION} in $PROGRAMFILES64\ZipCurrent for all users.$\r$\n$\r$\nSetup adds ZipCurrent to Open with and Default apps for ZIP, RAR and TGZ. Your existing defaults stay in place."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TEXT "ZipCurrent is ready. To open archives by double-click, select ZipCurrent in Settings > Apps > Default apps."
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

!macro CliLanguage CULTURE
    SetOutPath "$INSTDIR\${CULTURE}"
    File "${STAGE}\Cli\${CULTURE}\zipcurrent-cli.resources.dll"
!macroend

!macro RemoveLanguage CULTURE
    Delete "$INSTDIR\${CULTURE}\ZipCurrent.resources.dll"
    Delete "$INSTDIR\${CULTURE}\zipcurrent-cli.resources.dll"
    Delete "$INSTDIR\${CULTURE}\Unpakz.Presentation.resources.dll"
    Delete "$INSTDIR\${CULTURE}\Unpakz.Interop.resources.dll"
    RMDir "$INSTDIR\${CULTURE}"
!macroend

!macro Context
    SetRegView 64
    !ifdef TEST_ID
        SetShellVarContext current
        StrCpy $INSTDIR "${STAGE}\ZipCurrent Test ${TEST_ID}"
    !else
        SetShellVarContext all
        StrCpy $INSTDIR "$PROGRAMFILES64\ZipCurrent"
    !endif
!macroend

Function .onInit
    ${IfNot} ${RunningX64}
        MessageBox MB_ICONSTOP "ZipCurrent requires 64-bit Windows." /SD IDOK
        Abort
    ${EndIf}
    !insertmacro Context
FunctionEnd

Section "ZipCurrent"
    !insertmacro Context
    SetOutPath "$INSTDIR"
    File /r "${STAGE}\App\*"
    File "${STAGE}\Cli\zipcurrent-cli.exe"
    File "${STAGE}\Cli\zipcurrent-cli.exe.config"
    !insertmacro CliLanguage "fr"
    !insertmacro CliLanguage "es"
    !insertmacro CliLanguage "de"
    !insertmacro CliLanguage "pt"
    !insertmacro CliLanguage "zh-Hans"
    SetOutPath "$INSTDIR"
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    !include "${STAGE}\associations.nsh"
    WriteRegStr SHCTX "${ARP}" "DisplayName" "ZipCurrent"
    WriteRegStr SHCTX "${ARP}" "DisplayVersion" "${VERSION}"
    WriteRegStr SHCTX "${ARP}" "Publisher" "Jean-Francois Bobier"
    WriteRegStr SHCTX "${ARP}" "InstallLocation" "$INSTDIR"
    WriteRegStr SHCTX "${ARP}" "DisplayIcon" '"$INSTDIR\ZipCurrent.exe",0'
    WriteRegStr SHCTX "${ARP}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr SHCTX "${ARP}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
    WriteRegDWORD SHCTX "${ARP}" "NoModify" 1
    WriteRegDWORD SHCTX "${ARP}" "NoRepair" 1
    !ifndef TEST_ID
        CreateShortcut "$SMPROGRAMS\ZipCurrent.lnk" "$INSTDIR\ZipCurrent.exe"
        System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
    !endif
SectionEnd

Section "Uninstall"
    !insertmacro Context
    DeleteRegValue SHCTX "${REGBASE}Software\Classes\.zip\OpenWithProgids" "ZipCurrent.Archive"
    DeleteRegValue SHCTX "${REGBASE}Software\Classes\.rar\OpenWithProgids" "ZipCurrent.Archive"
    DeleteRegValue SHCTX "${REGBASE}Software\Classes\.tgz\OpenWithProgids" "ZipCurrent.Archive"
    DeleteRegValue SHCTX "${REGBASE}Software\RegisteredApplications" "ZipCurrent"
    DeleteRegKey SHCTX "${REGBASE}Software\Classes\Applications\ZipCurrent.exe"
    DeleteRegKey SHCTX "${REGBASE}Software\Classes\ZipCurrent.Archive"
    DeleteRegKey SHCTX "${REGBASE}Software\ZipCurrent\Capabilities"
    DeleteRegKey /ifempty SHCTX "${REGBASE}Software\ZipCurrent"
    DeleteRegKey SHCTX "${ARP}"
    !ifndef TEST_ID
        Delete "$SMPROGRAMS\ZipCurrent.lnk"
        System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
    !endif
    Delete "$INSTDIR\ZipCurrent.exe"
    Delete "$INSTDIR\ZipCurrent.exe.config"
    Delete "$INSTDIR\zipcurrent-cli.exe"
    Delete "$INSTDIR\zipcurrent-cli.exe.config"
    Delete "$INSTDIR\Unpakz.Interop.dll"
    Delete "$INSTDIR\Unpakz.Windows.dll"
    Delete "$INSTDIR\Unpakz.Presentation.dll"
    Delete "$INSTDIR\unpakz_native.dll"
    Delete "$INSTDIR\LICENSE"
    Delete "$INSTDIR\LICENSE-libarchive.txt"
    Delete "$INSTDIR\LICENSE-zlib-ng.txt"
    Delete "$INSTDIR\THIRD-PARTY.md"
    !insertmacro RemoveLanguage "fr"
    !insertmacro RemoveLanguage "es"
    !insertmacro RemoveLanguage "de"
    !insertmacro RemoveLanguage "pt"
    !insertmacro RemoveLanguage "zh-Hans"
    Delete "$INSTDIR\Uninstall.exe"
    RMDir "$INSTDIR"
SectionEnd
