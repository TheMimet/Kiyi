; Kıyı kurulumu. Yönetici izni istemez, yalnızca bu kullanıcıya kurar.
; Derleme: kurulum/derle.sh YAYIN_KLASÖRÜ SÜRÜM ÇIKTI.exe
Unicode true
SetCompressor /SOLID lzma
!include MUI2.nsh
!include WinVer.nsh
!include x64.nsh
!include LogicLib.nsh
!include FileFunc.nsh

!define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Kiyi"
Name "Kıyı"
OutFile "${CIKTI}"
InstallDir "$LOCALAPPDATA\Programs\Kiyi"
RequestExecutionLevel user
BrandingText "Kıyı ${SURUM}"
ShowInstDetails nevershow
ShowUninstDetails nevershow
VIProductVersion "${SURUM}.0"
VIAddVersionKey ProductName "Kıyı"
VIAddVersionKey FileDescription "Kıyı kurulumu"
VIAddVersionKey FileVersion "${SURUM}"
VIAddVersionKey ProductVersion "${SURUM}"
VIAddVersionKey LegalCopyright "github.com/TheMimet/Kiyi"

!define MUI_ICON "..\assets\kiyi.ico"
!define MUI_UNICON "..\assets\kiyi.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "kenar.bmp"
!define MUI_WELCOMEPAGE_TITLE "Kıyı'yı kur"
!define MUI_WELCOMEPAGE_TEXT "Çentik, görev çubuğu, Başlat paneli ve duvar kağıtları.$\r$\n$\r$\nYalnızca senin hesabına kurulur, yönetici izni istemez. İstediğin zaman Windows Ayarları > Uygulamalar'dan kaldırabilirsin.$\r$\n$\r$\nBaşlamak için Kur'a bas."
!define MUI_FINISHPAGE_TITLE "Kıyı hazır"
!define MUI_FINISHPAGE_TEXT "Sonradan Windows'un Başlat menüsünden açabilirsin."
!define MUI_FINISHPAGE_RUN "$INSTDIR\Kiyi.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Kıyı'yı şimdi aç"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Turkish"

; Açık Kıyı kendi menüsünden kapatılır: zorla kapatmak kaydedilmemiş notu götürebilir.
!macro KAPANSIN un
Function ${un}Kapansin
  ${Do}
    System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\Kiyi") p .r0'
    ${If} $0 = 0
      ${ExitDo}
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r0)'
    MessageBox MB_RETRYCANCEL|MB_ICONINFORMATION "Kıyı şu anda açık.$\r$\n$\r$\nSaatin yanındaki Kıyı simgesine sağ tıkla, Çıkış'ı seç, sonra Yeniden Dene'ye bas." /SD IDCANCEL IDRETRY +3
      SetErrorLevel 2
      Quit
  ${Loop}
  ; Gözcü süreç görev çubuğunu geri getirip birazdan kapanır; dosya o zaman serbest kalır.
  ${If} ${FileExists} "$INSTDIR\Kiyi.exe"
    ${For} $1 1 40
      ClearErrors
      FileOpen $0 "$INSTDIR\Kiyi.exe" a
      ${IfNot} ${Errors}
        FileClose $0
        ${ExitFor}
      ${EndIf}
      Sleep 250
    ${Next}
  ${EndIf}
FunctionEnd
!macroend
!insertmacro KAPANSIN ""
!insertmacro KAPANSIN "un."

Function .onInit
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastBuild} 19041
    MessageBox MB_OK|MB_ICONSTOP "Kıyı, 64 bit Windows 10 (2004 ve sonrası) ya da Windows 11 ister." /SD IDOK
    SetErrorLevel 3
    Quit
  ${EndIf}
FunctionEnd

Section
  Call Kapansin
  SetOutPath "$INSTDIR"
  SetOverwrite on
  DetailPrint "Dosyalar kopyalanıyor..."
  SetDetailsPrint none
  !include "${LISTE_KUR}"
  WriteUninstaller "$INSTDIR\Kaldir.exe"
  ExecWait '"$INSTDIR\Kiyi.exe" --kur'
  WriteRegStr HKCU "${UNKEY}" DisplayName "Kıyı"
  WriteRegStr HKCU "${UNKEY}" DisplayVersion "${SURUM}"
  WriteRegStr HKCU "${UNKEY}" DisplayIcon "$INSTDIR\Kiyi.exe"
  WriteRegStr HKCU "${UNKEY}" Publisher "TheMimet"
  WriteRegStr HKCU "${UNKEY}" URLInfoAbout "https://github.com/TheMimet/Kiyi"
  WriteRegStr HKCU "${UNKEY}" InstallLocation "$INSTDIR"
  WriteRegStr HKCU "${UNKEY}" UninstallString '"$INSTDIR\Kaldir.exe"'
  WriteRegStr HKCU "${UNKEY}" QuietUninstallString '"$INSTDIR\Kaldir.exe" /S'
  WriteRegDWORD HKCU "${UNKEY}" NoModify 1
  WriteRegDWORD HKCU "${UNKEY}" NoRepair 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  WriteRegDWORD HKCU "${UNKEY}" EstimatedSize $0
SectionEnd

Section Uninstall
  Call un.Kapansin
  ExecWait '"$INSTDIR\Kiyi.exe" --kaldir'
  Sleep 500
  !include "${LISTE_SIL}"
  Delete "$INSTDIR\Kaldir.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNKEY}"
  MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Ayarların, notların ve indirilen duvar kağıtları da silinsin mi?$\r$\n$\r$\nKıyı'yı yeniden kurmayı düşünüyorsan Hayır'ı seç." /SD IDNO IDNO +2
    RMDir /r "$LOCALAPPDATA\Kiyi"
SectionEnd
