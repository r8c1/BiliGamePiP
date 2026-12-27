; Tauri includes these definitions before constructing the Modern UI pages.
!include "nsDialogs.nsh"
!include "${__FILEDIR__}\upgrade.nsh"

!define MUI_HEADERIMAGE_RIGHT
!define MUI_TEXTCOLOR "25252B"
!define MUI_INSTFILESPAGE_COLORS "F5F5F6 1D1D20"
!define MUI_PAGE_CUSTOMFUNCTION_SHOW BgpWelcome
!define MUI_WELCOMEPAGE_TITLE "BiliGamePiP"
!define MUI_WELCOMEPAGE_TEXT " "

LangString BgpInstall 2052 "安装 BiliGamePiP"
LangString BgpInstall 1033 "Install BiliGamePiP"
LangString BgpUpgrade 2052 "升级 BiliGamePiP"
LangString BgpUpgrade 1033 "Upgrade BiliGamePiP"
LangString BgpIntro 2052 "把 B 站视频放在游戏一角，用快捷键控制播放。"
LangString BgpIntro 1033 "Pin a Bilibili video above your game and control playback with hotkeys."
LangString BgpScope 2052 "为当前用户安装"
LangString BgpScope 1033 "For your Windows account"
LangString BgpScopeInfo 2052 "下一步可以选择安装位置。安装完成后，可在设置中更改快捷键。"
LangString BgpScopeInfo 1033 "Choose an install folder on the next screen. You can customize hotkeys in Settings."
LangString BgpLegacy 2052 "检测到 1.4。安装时将备份你的设置，然后自动卸载旧版。"
LangString BgpLegacy 1033 "Setup will back up your preferences and remove version 1.4 from this computer."
LangString BgpKeep 2052 "保留快捷键和小窗设置"
LangString BgpKeep 1033 "Your preferences stay with you"
LangString BgpKeepInfo 2052 "卸载时请允许 Windows 权限请求。升级后需重新登录 B 站。"
LangString BgpKeepInfo 1033 "Allow the Windows prompt to remove 1.4. Sign in to Bilibili again after upgrading."
LangString BgpFinished 2052 "安装完成"
LangString BgpFinished 1033 "Ready to play"
LangString BgpReady 2052 "打开视频，点击“置顶小窗”。按小键盘 0 可以开启或关闭鼠标穿透。"
LangString BgpReady 1033 "Open a video, then pin the player. Use Num 0 to toggle click-through."
LangString BgpMoved 2052 "已卸载 1.4，个人设置已保留。首次打开 2.0 时请重新登录 B 站。"
LangString BgpMoved 1033 "Version 1.4 was removed. Your preferences are safe. Sign in again when you open BiliGamePiP."
LangString BgpRun 2052 "打开 BiliGamePiP"
LangString BgpRun 1033 "Open BiliGamePiP"
LangString BgpShortcut 2052 "创建桌面快捷方式"
LangString BgpShortcut 1033 "Create a desktop shortcut"

Var BgpFinishText
Var BgpHeadingFont
Var BgpBodyFont
Var BgpLabelFont

!macro NSIS_HOOK_PREINSTALL
  Call BgpMigrate
!macroend

!macro NSIS_HOOK_POSTINSTALL
  StrCpy $BgpFinishText "$(BgpReady)"
  ${If} $BgpMigrated == 1
    StrCpy $BgpFinishText "$(BgpMoved)"
    System::Call 'kernel32::CloseHandle(p $BgpMutex)'
  ${EndIf}
!macroend

; Use dialog units so controls scale with the active Windows installer font.
!macro BgpLine top height color font text
  ${NSD_CreateLabel} 124u ${top}u 186u ${height}u "${text}"
  Pop $0
  SetCtlColors $0 "${color}" "18181D"
  SendMessage $0 ${WM_SETFONT} ${font} 0
!macroend

; The template expands this hook after the welcome page variables and
; VERSION have been declared, before the finish page is generated.
!macro NSIS_HOOK_PREFINISHPAGE
  Function BgpWelcome
    Call BgpDetect
    ShowWindow $mui.WelcomePage.Title ${SW_HIDE}
    ShowWindow $mui.WelcomePage.Text ${SW_HIDE}
    SetCtlColors $mui.WelcomePage "" "18181D"
    StrCmp $BgpHeadingFont "" 0 fontsReady
    CreateFont $BgpHeadingFont "$(^Font)" 14 700
    CreateFont $BgpBodyFont "$(^Font)" 9 400
    CreateFont $BgpLabelFont "$(^Font)" 9 700
fontsReady:
    ${If} $BgpOldView == ""
      StrCpy $1 "$(BgpInstall)"
      StrCpy $2 "$(BgpIntro)"
      StrCpy $3 "$(BgpScope)"
      StrCpy $4 "$(BgpScopeInfo)"
    ${Else}
      StrCpy $1 "$(BgpUpgrade)"
      StrCpy $2 "$(BgpLegacy)"
      StrCpy $3 "$(BgpKeep)"
      StrCpy $4 "$(BgpKeepInfo)"
    ${EndIf}
    !insertmacro BgpLine 19 15 "FF91B0" $BgpLabelFont "WINDOWS x64   /   v${VERSION}"
    !insertmacro BgpLine 39 25 "FFFFFF" $BgpHeadingFont "$1"
    !insertmacro BgpLine 69 41 "D2D2DB" $BgpBodyFont "$2"
    !insertmacro BgpLine 116 17 "FFFFFF" $BgpLabelFont "$3"
    !insertmacro BgpLine 136 44 "C4C4D0" $BgpBodyFont "$4"
  FunctionEnd
  ; On success go directly to the last page instead of waiting for Next.
  !undef MUI_FINISHPAGE_NOAUTOCLOSE
  !define MUI_FINISHPAGE_TITLE "$(BgpFinished)"
  !define MUI_FINISHPAGE_TEXT "$BgpFinishText"
  !define MUI_FINISHPAGE_TEXT_LARGE
  !define MUI_FINISHPAGE_RUN_TEXT "$(BgpRun)"
  !undef MUI_FINISHPAGE_SHOWREADME_TEXT
  !define MUI_FINISHPAGE_SHOWREADME_TEXT "$(BgpShortcut)"
!macroend
