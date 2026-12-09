Unicode true
!include "MUI2.nsh"

!ifndef APP_VERSION
!define APP_VERSION "0.1.0-alpha"
!endif

!ifndef OUTPUT_FILE
!define OUTPUT_FILE "artifacts/p21/installers/SimuKit-Studio-Setup.exe"
!endif

!define APP_NAME "SimuKit Studio"
!define APP_ID "{C81D41F8-7AB5-40BC-AD2C-99099F74AC18}"
!define REPO_ROOT ".."

Name "${APP_NAME} ${APP_VERSION}"
OutFile "${OUTPUT_FILE}"
InstallDir "$LOCALAPPDATA\Programs\SimuKit Studio"
RequestExecutionLevel user
SetCompressor /SOLID zlib
SetDateSave on
ShowInstDetails show
ShowUnInstDetails show

!define MUI_ABORTWARNING
!define MUI_PAGE_HEADER_TEXT "Install SimuKit Studio"
!insertmacro MUI_PAGE_LICENSE "${REPO_ROOT}\LICENSE"
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Section "Studio" MainSection
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  File /r "${REPO_ROOT}\artifacts\p21\publish\studio\win-x64\*.*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateDirectory "$SMPROGRAMS\SimuKit"
  CreateShortcut "$SMPROGRAMS\SimuKit\SimuKit Studio.lnk" "$INSTDIR\SimuKit.Studio.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}" "DisplayName" "${APP_NAME}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
SectionEnd

Section "Uninstall"
  SetOutPath "$TEMP"
  SetShellVarContext current
  Delete "$SMPROGRAMS\SimuKit\SimuKit Studio.lnk"
  RMDir "$SMPROGRAMS\SimuKit"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir /r "$INSTDIR"
SectionEnd
