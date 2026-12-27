# Run only on disposable, GitHub-hosted Windows VMs. No user profiles or
# pre-existing installations may be changed by this integration test.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$IsWindows) {
  throw 'This test requires an ephemeral GitHub-hosted Windows runner.'
}
$oldKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{9F7C2B1A-4D83-4C12-9B24-E6A175C8F301}_is1'
$oldData = Join-Path $env:LOCALAPPDATA 'BiliGamePiP'
$newData = Join-Path $env:LOCALAPPDATA 'io.github.r8c1.biligamepip'
$backup = Join-Path $newData 'settings.v1.4.json'
$prefs = Join-Path $newData 'settings.json'
$legacyPrefs = Join-Path $oldData 'settings.json'
$newApp = Join-Path $env:LOCALAPPDATA 'BiliGamePiP 2\biligamepip.exe'
$legacyDir = Join-Path $env:RUNNER_TEMP 'Legacy BiliGamePiP 1.4'
$oldApp = Join-Path $legacyDir 'BiliGamePiP.exe'
$legacy = Join-Path $env:RUNNER_TEMP 'BiliGamePiP-Setup-1.4.0.exe'
$packages = @(Get-ChildItem src-tauri/target/release/bundle/nsis/*-setup.exe)
if ($packages.Count -ne 1) { throw 'Expected one 2.x installer' }
$setup = $packages[0].FullName
foreach ($path in @($oldKey, $legacyDir, $oldData, $newApp, $prefs, $backup)) {
  if (Test-Path -LiteralPath $path) { throw "Refusing to touch existing data at $path" }
}

function Invoke-SetupTest([string]$File, [string]$Options, [int]$Expected = 0) {
  $process = Start-Process -FilePath $File -ArgumentList $Options -PassThru
  if (-not $process.WaitForExit(90000)) {
    Stop-Process -Id $process.Id -Force
    throw "Installation timed out: $File"
  }
  if ($process.ExitCode -ne $Expected) {
    throw "$File returned $($process.ExitCode), expected $Expected"
  }
}

function Install-LegacyFixture {
  Invoke-SetupTest $legacy "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /DIR=`"$legacyDir`""
  $entry = Get-ItemProperty -LiteralPath $oldKey
  if (!(Test-Path $oldApp) -or $entry.DisplayVersion -ne '1.4.0') { throw 'Bad 1.4 installation' }
  $entry | Select-Object DisplayVersion, Publisher, InstallLocation, UninstallString | Format-List
}

function Assert-Migrated {
  if ((Test-Path $oldKey) -or (Test-Path $oldApp)) { throw 'Legacy installation is still present' }
  if (!(Test-Path $newApp)) { throw 'New executable missing' }
  foreach ($file in @($backup, $legacyPrefs)) {
    if ((Get-FileHash $file).Hash -ne $original) { throw "Settings changed: $file" }
  }
}

# The fixture is the original, immutable 1.4.0 release. Never run an
# unchecked download, even on a disposable machine.
$uri = 'https://github.com/r8c1/BiliGamePiP/releases/download/v1.4.0/BiliGamePiP-Setup-1.4.0.exe'
Invoke-WebRequest -Uri $uri -OutFile $legacy -MaximumRetryCount 2
if ((Get-FileHash $legacy).Hash -ne '90b5574ef53004027907ddf85dd1a39afbc33313364b1e4b4c9013f1ca4b409b') {
  throw 'Unexpected legacy installer digest'
}
Install-LegacyFixture
New-Item -ItemType Directory -Path $oldData, $newData -Force | Out-Null
'{"SeekSeconds":17,"MiniOpacity":0.65,"MiniX":-472,"PlayPause":{"Modifiers":2,"VirtualKey":83}}' |
  Set-Content -Encoding utf8NoBOM -Path $legacyPrefs
$original = (Get-FileHash $legacyPrefs).Hash

# The welcome screen must be informational only. Cancel before Install.
& "$PSScriptRoot/capture-installer.ps1" -Setup $setup
if (!(Test-Path $oldApp) -or (Test-Path $backup) -or (Test-Path $newApp)) {
  throw 'Installer modified the installation before user confirmation'
}

# Simulate an unwritable backup destination. Installation must be blocked.
$blocked = Join-Path $newData 'settings.v1.4.tmp'
New-Item -ItemType Directory -Path $blocked | Out-Null
Invoke-SetupTest $setup '/S' 2
if (!(Test-Path $oldApp) -or !(Test-Path $oldKey) -or (Test-Path $newApp)) {
  throw 'Failed backup did not protect the old installation'
}
[IO.Directory]::Delete($blocked)
Write-Host 'PASS: no removal after cancel or failed backup'

Invoke-SetupTest $setup '/S'
Assert-Migrated
Write-Host 'PASS: 1.4.0 removed, current-user install and original settings verified'

# Also cover users who already have both versions and changed 2.x settings.
'{"SeekSeconds":23,"Theme":"light"}' | Set-Content -Path $prefs -Encoding utf8NoBOM
$current = (Get-FileHash $prefs).Hash
Install-LegacyFixture
Invoke-SetupTest $setup '/S'
Assert-Migrated
if ((Get-FileHash $prefs).Hash -ne $current) { throw '2.x preferences overwritten' }
Write-Host 'PASS: coexisting 1.4 and 2.x, newer preferences preserved'

Invoke-SetupTest $setup '/S'
Assert-Migrated
if ((Get-FileHash $prefs).Hash -ne $current) { throw 'Preferences lost on repeat install' }
Invoke-SetupTest $newApp '--smoke-test --expect-installed'
Write-Host 'PASS: repeat install without legacy app and installed WebView2 smoke test'
