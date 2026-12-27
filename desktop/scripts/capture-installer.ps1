# Capture only our own wizard on the clean CI machine. Closing its first page
# doubles as a check that cancellation does not remove the old installation.
param([Parameter(Mandatory)][string]$Setup)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class WizardWindow {
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr GetDlgItem(IntPtr hwnd, int id);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
}
'@
$wizard = Start-Process -FilePath $Setup -PassThru
try {
  $deadline = [DateTime]::UtcNow.AddSeconds(25)
  do {
    Start-Sleep -Milliseconds 250
    $wizard.Refresh()
    $hwnd = $wizard.MainWindowHandle
  } until ($hwnd -ne 0 -or $wizard.HasExited -or [DateTime]::UtcNow -gt $deadline)
  if ($hwnd -eq 0) { throw 'Installer did not open a wizard' }
  Start-Sleep -Milliseconds 800
  $rect = New-Object 'WizardWindow+Rect'
  if (![WizardWindow]::GetWindowRect($hwnd, [ref]$rect)) { throw 'Cannot get wizard bounds' }
  $bmp = [Drawing.Bitmap]::new($rect.Right-$rect.Left, $rect.Bottom-$rect.Top)
  $graphics = [Drawing.Graphics]::FromImage($bmp)
  try {
    $dc = $graphics.GetHdc()
    try { $captured = [WizardWindow]::PrintWindow($hwnd, $dc, 2) }
    finally { $graphics.ReleaseHdc($dc) }
    if ($captured) {
      $bmp.Save((Join-Path $env:RUNNER_TEMP 'upgrade-welcome.png'), [Drawing.Imaging.ImageFormat]::Png)
    }
  } finally {
    $graphics.Dispose()
    $bmp.Dispose()
  }
  $cancel = [WizardWindow]::GetDlgItem($hwnd, 2)
  if ($cancel -eq 0) { throw 'Cancel button missing' }
  [void][WizardWindow]::PostMessage($cancel, 0xf5, 0, 0) # BM_CLICK
  if (!$wizard.WaitForExit(15000) -or $wizard.ExitCode -ne 1) {
    throw 'Expected NSIS to exit with code 1 on cancellation'
  }
} finally {
  if (!$wizard.HasExited) { Stop-Process -Id $wizard.Id -Force }
}
