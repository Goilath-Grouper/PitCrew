; Pit Crew setup. Installs normally, or just puts a portable copy in a folder.
; Switches: /S silent, /PORTABLE portable copy, /NODESKTOP no desktop shortcut, /D=folder (must be last)
Unicode true
!include MUI2.nsh
!include FileFunc.nsh
!include LogicLib.nsh
!include nsDialogs.nsh
!include Sections.nsh
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\PitCrew"
!define MUTEX "PitCrew.One"
Name "Pit Crew"
OutFile "out\PitCrew-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\Pit Crew"
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
BrandingText "Pit Crew ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey ProductName "Pit Crew"
VIAddVersionKey ProductVersion "${VERSION}"
VIAddVersionKey FileVersion "${VERSION}"
VIAddVersionKey FileDescription "Pit Crew setup"
VIAddVersionKey LegalCopyright "Pit Crew"

Var Portable
Var AutoDir      ; the folder setup suggested, so a folder the person picked is never replaced
Var NormalDir
Var RadioNormal
Var RadioPortable

!define MUI_ICON "src\app.ico"
!define MUI_UNICON "src\app.ico"
!define MUI_ABORTWARNING
Page custom ChoicePage ChoiceLeave
!define MUI_DIRECTORYPAGE_TEXT_TOP "Choose the folder for Pit Crew. To use another folder or drive, click Browse."
!insertmacro MUI_PAGE_DIRECTORY
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipIfPortable
!define MUI_COMPONENTSPAGE_NODESC
!define MUI_COMPONENTSPAGE_TEXT_TOP "Choose the shortcuts you want."
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_NOAUTOCLOSE
!define MUI_FINISHPAGE_TITLE "Pit Crew is ready"
!define MUI_FINISHPAGE_TEXT "Pit Crew is in:$\r$\n$INSTDIR"
!define MUI_FINISHPAGE_RUN "$INSTDIR\PitCrew.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Open Pit Crew now"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

; Never close the app by force: it could be in the middle of a compile.
!macro WaitForClose un
Function ${un}WaitForClose
  again:
  System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "${MUTEX}") p .r0'
  ${If} $0 P<> 0
    System::Call 'kernel32::CloseHandle(p r0)'
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Pit Crew is open. Right-click its icon near the clock, choose Exit, then click Retry." /SD IDCANCEL IDRETRY again
    SetErrorLevel 3
    Quit
  ${EndIf}
FunctionEnd
!macroend
!insertmacro WaitForClose ""
!insertmacro WaitForClose "un."

Section "Pit Crew" SecApp
  SectionIn RO
  SetOutPath "$INSTDIR"
  ClearErrors
  File "out\PitCrew.exe"
  File "out\README.txt"
  ${If} ${Errors}
    MessageBox MB_OK|MB_ICONSTOP "Pit Crew couldn't be saved in that folder. Run setup again and choose another one." /SD IDOK
    SetErrorLevel 2
    Quit
  ${EndIf}
  ${If} $Portable == 0
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    WriteRegStr HKCU "${KEY}" "DisplayName" "Pit Crew"
    WriteRegStr HKCU "${KEY}" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "${KEY}" "Publisher" "Pit Crew"
    WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\PitCrew.exe"
    WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr HKCU "${KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
    WriteRegStr HKCU "${KEY}" "URLInfoAbout" "https://github.com/Goilath-Grouper/PitCrew"
    WriteRegDWORD HKCU "${KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
    WriteRegDWORD HKCU "${KEY}" "EstimatedSize" 250
  ${EndIf}
SectionEnd

Section "Start menu shortcut" SecMenu
  ${If} $Portable == 0
    CreateShortcut "$SMPROGRAMS\Pit Crew.lnk" "$INSTDIR\PitCrew.exe"
  ${EndIf}
SectionEnd

Section "Desktop shortcut" SecDesk
  ${If} $Portable == 0
    CreateShortcut "$DESKTOP\Pit Crew.lnk" "$INSTDIR\PitCrew.exe"
  ${EndIf}
SectionEnd

Function .onInit
  SetRegView 64
  StrCpy $NormalDir "$LOCALAPPDATA\Programs\Pit Crew"
  ReadRegStr $0 HKCU "${KEY}" "InstallLocation"
  ${If} $0 != ""
    StrCpy $1 $NormalDir
    StrCpy $NormalDir $0
    ${If} $INSTDIR == $1
      StrCpy $INSTDIR $0
    ${EndIf}
  ${EndIf}
  StrCpy $AutoDir $NormalDir
  StrCpy $Portable 0
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/PORTABLE" $1
  ${IfNot} ${Errors}
    StrCpy $Portable 1
  ${EndIf}
  ClearErrors
  ${GetOptions} $0 "/NODESKTOP" $1
  ${IfNot} ${Errors}
    !insertmacro UnselectSection ${SecDesk}
  ${EndIf}
  Call Suggest
  ${If} ${Silent}
    Call ApplyMode
  ${EndIf}
  Call WaitForClose
FunctionEnd

Function Suggest
  ; Portable copies go on this person's own desktop unless they choose somewhere else, such as a USB stick.
  ${If} $INSTDIR == $AutoDir
    ${If} $Portable == 1
      SetShellVarContext current
      StrCpy $INSTDIR "$DESKTOP\Pit Crew"
    ${Else}
      StrCpy $INSTDIR $NormalDir
    ${EndIf}
    StrCpy $AutoDir $INSTDIR
  ${EndIf}
FunctionEnd

Function ApplyMode
  ${If} $Portable == 1
    SetShellVarContext current
  ${Else}
    SetShellVarContext current
  ${EndIf}
FunctionEnd

Function ChoicePage
  !insertmacro MUI_HEADER_TEXT "Set up Pit Crew ${VERSION}" "Choose how you want to use it."
  nsDialogs::Create 1018
  Pop $0
  ${NSD_CreateRadioButton} 0 6u 100% 12u "&Install on this PC (recommended)"
  Pop $RadioNormal
  ${NSD_AddStyle} $RadioNormal ${WS_GROUP}
  ${NSD_CreateLabel} 14u 20u 280u 20u "Adds shortcuts, and you can remove it from Windows Settings like any other app."
  Pop $0
  ${NSD_CreateRadioButton} 0 52u 100% 12u "&Portable copy"
  Pop $RadioPortable
  ${NSD_CreateLabel} 14u 66u 280u 28u "Only puts the app in a folder you choose, such as one on a USB stick. No shortcuts and nothing added to Windows. To remove it, delete the folder."
  Pop $0
  ${NSD_CreateLabel} 0 112u 100% 12u "Both kinds can update themselves."
  Pop $0
  ${If} $Portable == 1
    ${NSD_Check} $RadioPortable
  ${Else}
    ${NSD_Check} $RadioNormal
  ${EndIf}
  nsDialogs::Show
FunctionEnd

Function ChoiceLeave
  ${NSD_GetState} $RadioPortable $0
  ${If} $0 == ${BST_CHECKED}
    StrCpy $Portable 1
  ${Else}
    StrCpy $Portable 0
  ${EndIf}
  Call Suggest
  Call ApplyMode
FunctionEnd

Function SkipIfPortable
  ${If} $Portable == 1
    Abort
  ${EndIf}
FunctionEnd

Function un.onInit
  SetRegView 64
  SetShellVarContext current
  Call un.WaitForClose
FunctionEnd

Section "Uninstall"
  ; Only Pit Crew's own files, so anything else saved in this folder is kept.
  Delete "$INSTDIR\PitCrew.exe"
  Delete "$INSTDIR\PitCrew.exe.old"
  Delete "$INSTDIR\PitCrew.exe.new"
  Delete "$INSTDIR\README.txt"
  Delete "$INSTDIR\Uninstall.exe"
  ${If} ${FileExists} "$INSTDIR\Data\*.*"
    MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Also delete Pit Crew's settings and its backups of your project files?" /SD IDNO IDNO keep
    RMDir /r "$INSTDIR\Data"
    keep:
  ${EndIf}
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\Pit Crew.lnk"
  Delete "$DESKTOP\Pit Crew.lnk"
  Delete "$SENDTO\Pit Crew.lnk"
  ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "PitCrew"
  ${If} $0 == '"$INSTDIR\PitCrew.exe" --tray'
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "PitCrew"
  ${EndIf}
  DeleteRegKey HKCU "${KEY}"
SectionEnd
