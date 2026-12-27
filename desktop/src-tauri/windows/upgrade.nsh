; The 1.4 installer used this Inno Setup AppId and required admin rights.
; Never elevate an uninstall command taken from a user-writable HKCU entry.
!define BGP_OLD_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\{9F7C2B1A-4D83-4C12-9B24-E6A175C8F301}_is1"
!define BGP_DATA "$LOCALAPPDATA\io.github.r8c1.biligamepip"
!define BGP_PREFS "$LOCALAPPDATA\BiliGamePiP\settings.json"

Var BgpOldView
Var BgpOldDir
Var BgpUninstaller
Var BgpMigrated
Var BgpMutex

LangString BgpInvalid 2052 "无法核实 1.4 的卸载程序。请在 Windows 的已安装应用中卸载 BiliGamePiP 1.4，再重新安装。"
LangString BgpInvalid 1033 "Could not verify the 1.4 uninstaller. Remove BiliGamePiP 1.4 from Windows Installed apps, then restart setup."
LangString BgpClose 2052 "请从托盘退出 BiliGamePiP 1.4，以便保存最新设置，然后点击“重试”。"
LangString BgpClose 1033 "Exit BiliGamePiP 1.4 from the tray to save your latest settings, then click Retry."
LangString BgpBackupError 2052 "无法备份旧版设置。请检查磁盘空间和文件权限。旧版尚未卸载。"
LangString BgpBackupError 1033 "Could not back up settings. Check disk space and permissions. The old version is still installed."
LangString BgpTargetError 2052 "无法写入安装目录。请重新运行安装程序，选择可写入的目录。旧版尚未卸载。"
LangString BgpTargetError 1033 "Cannot write to the install folder. Restart setup and choose a writable folder. The old version is still installed."
LangString BgpRemoveError 2052 "1.4 卸载未完成。请允许 Windows 权限请求，或从已安装应用中卸载旧版后再试。"
LangString BgpRemoveError 1033 "Could not finish removing 1.4. Allow the Windows permission prompt or remove it from Installed apps, then try again."
LangString BgpSaving 2052 "正在备份 1.4 的设置…"
LangString BgpSaving 1033 "Backing up settings from 1.4…"
LangString BgpRemoving 2052 "正在卸载 BiliGamePiP 1.4…"
LangString BgpRemoving 1033 "Removing BiliGamePiP 1.4…"

!macro BgpFail message
  DetailPrint "$(${message})"
  MessageBox MB_OK|MB_ICONSTOP "$(${message})" /SD IDOK
  SetErrorLevel 2
  Abort
!macroend

; Read-only detection for the welcome page. An in-app patch from 1.3 can
; update the EXE without updating DisplayVersion, so also check its version.
Function BgpDetect
  StrCpy $BgpOldView ""
  ReadRegStr $0 HKLM64 "${BGP_OLD_KEY}" "DisplayVersion"
  StrCmp $0 "" 0 check64
  ReadRegStr $0 HKLM32 "${BGP_OLD_KEY}" "DisplayVersion"
  StrCmp $0 "" done
  StrCpy $BgpOldView "32"
  ReadRegStr $BgpOldDir HKLM32 "${BGP_OLD_KEY}" "InstallLocation"
  ReadRegStr $BgpUninstaller HKLM32 "${BGP_OLD_KEY}" "UninstallString"
  Goto version
check64:
  StrCpy $BgpOldView "64"
  ReadRegStr $BgpOldDir HKLM64 "${BGP_OLD_KEY}" "InstallLocation"
  ReadRegStr $BgpUninstaller HKLM64 "${BGP_OLD_KEY}" "UninstallString"
version:
  StrCpy $1 $0 4
  StrCmp $1 "1.4." done
  StrCmp $0 "1.4" done
  StrCmp $BgpOldDir "" skip
  ClearErrors
  GetDLLVersion "$BgpOldDir\BiliGamePiP.exe" $1 $2
  IfErrors skip
  IntCmp $1 0x00010004 done
skip:
  StrCpy $BgpOldView ""
done:
  ClearErrors
FunctionEnd

Function BgpVerify
  StrCmp $BgpOldDir "" invalid
  StrCmp $BgpUninstaller "" invalid
  StrCmp $BgpOldView "64" 0 view32
  ReadRegStr $0 HKLM64 "${BGP_OLD_KEY}" "Publisher"
  Goto publisher
view32:
  ReadRegStr $0 HKLM32 "${BGP_OLD_KEY}" "Publisher"
publisher:
  StrCmp $0 "BiliGamePiP" 0 invalid
  ; Only accept a local absolute path. Never pass registry arguments to a shell.
  StrCpy $0 $BgpOldDir 2 1
  StrCmp $0 ":\" 0 invalid
  StrCpy $0 $BgpOldDir 1 -1
  StrCmp $0 "\" 0 +2
  StrCpy $BgpOldDir $BgpOldDir -1
  StrCmp $BgpOldDir $INSTDIR invalid
  StrCpy $0 $BgpUninstaller 1
  StrCmp $0 '"' 0 basename
  StrCpy $0 $BgpUninstaller 1 -1
  StrCmp $0 '"' 0 invalid
  StrCpy $BgpUninstaller $BgpUninstaller -1 1
basename:
  ; Inno names its uninstallers uninsNNN.exe. Prefixing 1 keeps leading
  ; zeroes decimal while the round-trip rejects non-numeric suffixes.
  StrCpy $0 $BgpUninstaller 3 -7
  IntFmt $1 "%u" "1$0"
  StrCmp $1 "1$0" 0 invalid
  StrCmp $BgpUninstaller "$BgpOldDir\unins$0.exe" 0 invalid
  IfFileExists "$BgpOldDir\unins$0.dat" 0 invalid
  IfFileExists "$BgpUninstaller" 0 invalid
  IfFileExists "$BgpOldDir\BiliGamePiP.exe" 0 invalid
  Return
invalid:
  !insertmacro BgpFail BgpInvalid
FunctionEnd

Function BgpWaitForExit
  ; A 1.4 in-app update launches setup just before closing the old window.
  ; Hold its single-instance mutex during migration. Never kill by EXE name.
wait:
  StrCpy $2 25
retry:
  System::Call 'kernel32::CreateMutexW(p 0, i 0, w "Local\BiliGamePiP_SingleInstance_v1") p.r0 ?e'
  Pop $1
  StrCmp $0 0 busy
  StrCmp $1 183 0 acquired
  System::Call 'kernel32::CloseHandle(p r0)'
busy:
  Sleep 100
  IntOp $2 $2 - 1
  IntCmp $2 0 prompt prompt retry
prompt:
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(BgpClose)" /SD IDCANCEL IDRETRY wait
  SetErrorLevel 2
  Abort
acquired:
  StrCpy $BgpMutex $0
FunctionEnd

Function BgpBackup
  ; Keep the source and any existing 2.x settings intact. Publish the
  ; recovery copy atomically so an interrupted retry cannot truncate it.
  DetailPrint "$(BgpSaving)"
  ClearErrors
  CreateDirectory "${BGP_DATA}"
  IfErrors failed
  System::Call 'kernel32::CopyFileW(w "${BGP_PREFS}", w "${BGP_DATA}\settings.v1.4.tmp", i 0) i.r0 ?e'
  Pop $1
  StrCmp $0 0 missing
  System::Call 'kernel32::MoveFileExW(w "${BGP_DATA}\settings.v1.4.tmp", w "${BGP_DATA}\settings.v1.4.json", i 9) i.r0'
  StrCmp $0 0 failed done
missing:
  ; A user who installed but never ran 1.4 has no settings file.
  StrCmp $1 2 done
  StrCmp $1 3 done
failed:
  !insertmacro BgpFail BgpBackupError
done:
  ClearErrors
FunctionEnd

Function BgpMigrate
  Call BgpDetect
  StrCmp $BgpOldView "" done
  Call BgpVerify
  ; Tauri has selected the destination. Check it before removing 1.4,
  ; particularly if the user chose a protected system folder.
  ClearErrors
  GetTempFileName $0 "$INSTDIR"
  IfErrors unwritable
  Delete "$0"
  IfErrors unwritable
  Call BgpWaitForExit
  Call BgpBackup
  DetailPrint "$(BgpRemoving)"
  SetOutPath "$SYSDIR"
  ClearErrors
  ExecShellWait "runas" "$BgpUninstaller" "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES" SW_SHOWNORMAL
  IfErrors failed
  SetOutPath $INSTDIR
  ; ShellExecute's success only confirms that a process started. Check
  ; both the machine registration and the installed executable after exit.
  ReadRegStr $0 HKLM64 "${BGP_OLD_KEY}" "DisplayVersion"
  StrCmp $0 "" 0 failed
  ReadRegStr $0 HKLM32 "${BGP_OLD_KEY}" "DisplayVersion"
  StrCmp $0 "" 0 failed
  IfFileExists "$BgpOldDir\BiliGamePiP.exe" failed
  StrCpy $BgpMigrated 1
  Goto done
unwritable:
  !insertmacro BgpFail BgpTargetError
failed:
  !insertmacro BgpFail BgpRemoveError
done:
  ClearErrors
FunctionEnd
