$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$IsWindows) {
  throw 'This test requires an ephemeral GitHub-hosted Windows runner.'
}
$app = Join-Path $env:LOCALAPPDATA 'BiliGamePiP 2\biligamepip.exe'
$prefs = Join-Path $env:LOCALAPPDATA 'io.github.r8c1.biligamepip\settings.json'
$original = (Get-FileHash -LiteralPath $prefs).Hash
# The NSIS payload includes Tauri's bundle marker. Compare it with a
# direct installation of this same package, not the portable binary.
$release = (Get-FileHash -LiteralPath $app).Hash
Copy-Item -LiteralPath 'src-tauri/target/debug/biligamepip.exe' -Destination $app -Force
if ((Get-FileHash -LiteralPath $app).Hash -eq $release) { throw 'Test client was not installed' }
$client = Start-Process -FilePath $app -ArgumentList '--smoke-test --test-update' -PassThru
if (!$client.WaitForExit(90000)) { throw 'Timed out waiting for the test client to start NSIS' }
if ($client.ExitCode -ne 0) { throw "Update UI failed at step $($client.ExitCode)" }
$deadline = [DateTime]::UtcNow.AddSeconds(75)
do {
  Start-Sleep -Milliseconds 75
  $restarted = Get-Process -Name biligamepip -ErrorAction SilentlyContinue |
    Where-Object { $_.Id -ne $client.Id -and $_.Path -eq $app } | Select-Object -First 1
} until ($restarted -or [DateTime]::UtcNow -ge $deadline)
if (!$restarted) { throw 'Installed application did not restart automatically' }
$null = $restarted.Handle
if (!$restarted.WaitForExit(45000) -or $restarted.ExitCode -ne 0) {
  throw "Restarted client failed its WebView2 smoke test: $($restarted.ExitCode)"
}
if ((Get-FileHash -LiteralPath $app).Hash -ne $release) { throw 'Wrong version after restart' }
if ((Get-FileHash -LiteralPath $prefs).Hash -ne $original) { throw 'Preferences changed on update' }
Write-Host 'PASS: installed EXE matches the tested release, preferences intact'
