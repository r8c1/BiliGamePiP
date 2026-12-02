using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BiliGamePiP.Services;

public enum DownloadRouteMode
{
    AutoMirror,
    DirectGitHub
}

public sealed class DownloadProgress
{
    public long BytesDownloaded { get; init; }
    public long? TotalBytes { get; init; }
    public double BytesPerSecond { get; init; }
    public string RouteLabel { get; init; } = string.Empty;
    public string? PhaseMessage { get; init; }
}

public sealed class UpdateInfo
{
    public required string TagName { get; init; }
    public required Version Version { get; init; }
    public required string ReleasePageUrl { get; init; }

    public string? PatchDownloadUrl { get; init; }
    public string? PatchFileName { get; init; }
    public long PatchSizeBytes { get; init; }
    public string? PatchSha256 { get; init; }

    public string? InstallerDownloadUrl { get; init; }
    public string? InstallerFileName { get; init; }
    public long InstallerSizeBytes { get; init; }
    public string? InstallerSha256 { get; init; }

    public string ReleaseNotes { get; init; } = string.Empty;

    public bool CanUseFastPatch =>
        !string.IsNullOrWhiteSpace(PatchDownloadUrl) &&
        UpdateService.IsCurrentInstallPatchable();
}

public static class UpdateService
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/r8c1/BiliGamePiP/releases/latest";

    private static readonly (string Name, string Prefix)[] MirrorPrefixes =
    [
        ("镜像线路 1", "https://gh-proxy.com/"),
        ("镜像线路 2", "https://ghfast.top/"),
        ("镜像线路 3", "https://ghproxy.net/")
    ];

    private static readonly HttpClient ApiClient = CreateClient(TimeSpan.FromSeconds(10));
    private static readonly HttpClient DownloadClient = CreateClient(Timeout.InfiniteTimeSpan);

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"BiliGamePiP/{CurrentVersionText}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        return client;
    }

    public static Version CurrentVersion
    {
        get
        {
            var raw = Assembly.GetExecutingAssembly().GetName().Version;
            if (raw is null) return new Version(1, 3, 0);
            return new Version(raw.Major, raw.Minor, Math.Max(0, raw.Build));
        }
    }

    public static string CurrentVersionText => $"v{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    public static bool IsCurrentInstallPatchable()
    {
        try
        {
            string baseDir = AppContext.BaseDirectory;
            if (!File.Exists(Path.Combine(baseDir, "BiliGamePiP.exe")) ||
                !File.Exists(Path.Combine(baseDir, "BiliGamePiP.dll")))
            {
                return false;
            }

            string probe = Path.Combine(baseDir, $".bgp_write_probe_{Environment.ProcessId}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await ApiClient.GetAsync(LatestReleaseApiUrl, ct);
            if (!resp.IsSuccessStatusCode) return null;

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? string.Empty) : string.Empty;
            if (!TryParseVersion(tag, out var latestVer)) return null;

            if (latestVer <= CurrentVersion)
            {
                return null;
            }

            string htmlUrl = root.TryGetProperty("html_url", out var urlEl)
                ? (urlEl.GetString() ?? "https://github.com/r8c1/BiliGamePiP/releases/latest")
                : "https://github.com/r8c1/BiliGamePiP/releases/latest";

            string body = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? string.Empty) : string.Empty;

            string? patchUrl = null;
            string? patchName = null;
            long patchSize = 0;
            string? patchSha = null;

            string? exeUrl = null;
            string? exeName = null;
            long exeSize = 0;
            string? exeSha = null;

            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var n) ? (n.GetString() ?? string.Empty) : string.Empty;
                    string? url = asset.TryGetProperty("browser_download_url", out var d) ? d.GetString() : null;
                    long size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var bytes) ? bytes : 0;
                    string? sha = ParseSha256Digest(asset.TryGetProperty("digest", out var dg) ? dg.GetString() : null);

                    if (patchUrl is null &&
                        name.Contains("Patch", StringComparison.OrdinalIgnoreCase) &&
                        name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        patchName = name;
                        patchUrl = url;
                        patchSize = size;
                        patchSha = sha;
                    }
                    else if (exeUrl is null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        exeName = name;
                        exeUrl = url;
                        exeSize = size;
                        exeSha = sha;
                    }
                }
            }

            return new UpdateInfo
            {
                TagName = tag,
                Version = latestVer,
                ReleasePageUrl = htmlUrl,
                PatchDownloadUrl = patchUrl,
                PatchFileName = patchName,
                PatchSizeBytes = patchSize,
                PatchSha256 = patchSha,
                InstallerDownloadUrl = exeUrl,
                InstallerFileName = exeName,
                InstallerSizeBytes = exeSize,
                InstallerSha256 = exeSha,
                ReleaseNotes = body.Trim()
            };
        }
        catch
        {
            return null;
        }
    }

    public static Task<string> DownloadPatchAsync(
        UpdateInfo info,
        DownloadRouteMode routeMode,
        IProgress<DownloadProgress> progress,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(info.PatchDownloadUrl))
        {
            throw new InvalidOperationException("当前 Release 未附带增量补丁包。");
        }

        string fileName = string.IsNullOrWhiteSpace(info.PatchFileName)
            ? $"BiliGamePiP-Patch-{info.Version}.zip"
            : info.PatchFileName;

        return DownloadAssetWithFallbackAsync(
            info.PatchDownloadUrl,
            fileName,
            info.PatchSizeBytes,
            info.PatchSha256,
            routeMode,
            progress,
            ct);
    }

    public static Task<string> DownloadInstallerAsync(
        UpdateInfo info,
        DownloadRouteMode routeMode,
        IProgress<DownloadProgress> progress,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(info.InstallerDownloadUrl))
        {
            throw new InvalidOperationException("当前 Release 未附带 .exe 安装包。");
        }

        string fileName = string.IsNullOrWhiteSpace(info.InstallerFileName)
            ? $"BiliGamePiP-Setup-{info.Version}.exe"
            : info.InstallerFileName;

        return DownloadAssetWithFallbackAsync(
            info.InstallerDownloadUrl,
            fileName,
            info.InstallerSizeBytes,
            info.InstallerSha256,
            routeMode,
            progress,
            ct);
    }

    private static async Task<string> DownloadAssetWithFallbackAsync(
        string originalUrl,
        string fileName,
        long expectedSize,
        string? expectedSha256,
        DownloadRouteMode routeMode,
        IProgress<DownloadProgress> progress,
        CancellationToken ct)
    {
        string targetDir = Path.Combine(Path.GetTempPath(), "BiliGamePiP_Updates");
        Directory.CreateDirectory(targetDir);
        string targetPath = Path.Combine(targetDir, fileName);
        string tempPath = targetPath + ".part";

        var routes = BuildRoutes(originalUrl, expectedSha256, routeMode);
        var errors = new List<string>();

        foreach (var (routeLabel, candidateUrl, isMirror) in routes)
        {
            ct.ThrowIfCancellationRequested();

            progress.Report(new DownloadProgress
            {
                BytesDownloaded = 0,
                TotalBytes = expectedSize > 0 ? expectedSize : null,
                RouteLabel = routeLabel,
                PhaseMessage = $"正在连接 {routeLabel}..."
            });

            try
            {
                // 镜像线路 8 秒连不上快速切换，官方直连给 20 秒
                using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                connectCts.CancelAfter(isMirror ? TimeSpan.FromSeconds(8) : TimeSpan.FromSeconds(20));

                using var resp = await DownloadClient.GetAsync(
                    candidateUrl,
                    HttpCompletionOption.ResponseHeadersRead,
                    connectCts.Token);

                if (!resp.IsSuccessStatusCode)
                {
                    errors.Add($"{routeLabel}: HTTP {(int)resp.StatusCode}");
                    continue;
                }

                string? mediaType = resp.Content.Headers.ContentType?.MediaType;
                if (!string.IsNullOrEmpty(mediaType) &&
                    mediaType.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add($"{routeLabel}: 返回了异常网页内容");
                    continue;
                }

                long? total = resp.Content.Headers.ContentLength ?? (expectedSize > 0 ? expectedSize : null);
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using (var dst = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    byte[] buffer = new byte[81920];
                    long downloaded = 0;
                    long windowBytes = 0;
                    var sw = Stopwatch.StartNew();
                    double lastReportMs = 0;
                    double currentSpeed = 0;

                    int read;
                    while ((read = await src.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
                    {
                        await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                        downloaded += read;
                        windowBytes += read;

                        double elapsedMs = sw.Elapsed.TotalMilliseconds;
                        if (elapsedMs - lastReportMs >= 200 || (total.HasValue && downloaded >= total.Value))
                        {
                            double deltaSec = Math.Max(0.05, (elapsedMs - lastReportMs) / 1000.0);
                            double instantSpeed = windowBytes / deltaSec;
                            currentSpeed = currentSpeed <= 0 ? instantSpeed : (currentSpeed * 0.65 + instantSpeed * 0.35);
                            windowBytes = 0;
                            lastReportMs = elapsedMs;

                            progress.Report(new DownloadProgress
                            {
                                BytesDownloaded = downloaded,
                                TotalBytes = total,
                                BytesPerSecond = currentSpeed,
                                RouteLabel = routeLabel
                            });
                        }
                    }
                }

                if (!string.IsNullOrWhiteSpace(expectedSha256))
                {
                    progress.Report(new DownloadProgress
                    {
                        BytesDownloaded = total ?? 1,
                        TotalBytes = total ?? 1,
                        RouteLabel = routeLabel,
                        PhaseMessage = "正在校验 SHA-256 文件完整性..."
                    });

                    string actualSha = await ComputeFileSha256Async(tempPath, ct);
                    if (!string.Equals(actualSha, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        TryDeleteFile(tempPath);
                        errors.Add($"{routeLabel}: SHA-256 校验不匹配");
                        continue;
                    }
                }

                if (File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }
                File.Move(tempPath, targetPath);
                return targetPath;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                TryDeleteFile(tempPath);
                throw;
            }
            catch (OperationCanceledException)
            {
                TryDeleteFile(tempPath);
                errors.Add($"{routeLabel}: 连接超时");
            }
            catch (Exception ex)
            {
                TryDeleteFile(tempPath);
                errors.Add($"{routeLabel}: {ex.Message}");
            }
        }

        throw new IOException("所有下载线路均失败（" + string.Join("；", errors) + "）");
    }

    public static void ApplyPatchAndLaunchRestart(string patchZipPath, Version targetVersion)
    {
        string updatesRoot = Path.Combine(Path.GetTempPath(), "BiliGamePiP_Updates");
        string stageDir = Path.Combine(updatesRoot, $"stage_{targetVersion}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(stageDir);

        ExtractZipSafely(patchZipPath, stageDir);

        if (!File.Exists(Path.Combine(stageDir, "BiliGamePiP.exe")) ||
            !File.Exists(Path.Combine(stageDir, "BiliGamePiP.dll")))
        {
            throw new InvalidDataException("补丁包内容不完整，缺少核心程序文件。");
        }

        string appDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string exePath = Path.Combine(appDir, "BiliGamePiP.exe");
        string scriptPath = Path.Combine(updatesRoot, "apply_patch.ps1");

        const string scriptContent = """
            param(
                [int]$ParentPid,
                [string]$SourceDir,
                [string]$TargetDir,
                [string]$ExePath,
                [string]$ZipPath
            )
            $ErrorActionPreference = 'Stop'

            $deadline = (Get-Date).AddSeconds(15)
            while ((Get-Date) -lt $deadline) {
                if (-not (Get-Process -Id $ParentPid -ErrorAction SilentlyContinue)) { break }
                Start-Sleep -Milliseconds 200
            }
            Start-Sleep -Milliseconds 300

            for ($attempt = 1; $attempt -le 6; $attempt++) {
                try {
                    Copy-Item -Path (Join-Path $SourceDir '*') -Destination $TargetDir -Recurse -Force -ErrorAction Stop
                    break
                } catch {
                    if ($attempt -eq 6) { throw }
                    Start-Sleep -Milliseconds 500
                }
            }

            Start-Process -FilePath $ExePath -WorkingDirectory $TargetDir

            Start-Sleep -Seconds 2
            Remove-Item -Path $SourceDir -Recurse -Force -ErrorAction SilentlyContinue
            Remove-Item -Path $ZipPath -Force -ErrorAction SilentlyContinue
            """;

        File.WriteAllText(scriptPath, scriptContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-WindowStyle");
        psi.ArgumentList.Add("Hidden");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(scriptPath);
        psi.ArgumentList.Add("-ParentPid");
        psi.ArgumentList.Add(Environment.ProcessId.ToString());
        psi.ArgumentList.Add("-SourceDir");
        psi.ArgumentList.Add(stageDir);
        psi.ArgumentList.Add("-TargetDir");
        psi.ArgumentList.Add(appDir);
        psi.ArgumentList.Add("-ExePath");
        psi.ArgumentList.Add(exePath);
        psi.ArgumentList.Add("-ZipPath");
        psi.ArgumentList.Add(patchZipPath);

        Process.Start(psi);
    }

    private static List<(string Label, string Url, bool IsMirror)> BuildRoutes(
        string originalUrl,
        string? expectedSha256,
        DownloadRouteMode routeMode)
    {
        var routes = new List<(string, string, bool)>();

        // 仅当存在官方 SHA-256 校验值时才启用镜像加速，确保绝对安全
        if (routeMode == DownloadRouteMode.AutoMirror && !string.IsNullOrWhiteSpace(expectedSha256))
        {
            foreach (var (name, prefix) in MirrorPrefixes)
            {
                routes.Add((name, prefix + originalUrl, true));
            }
        }

        routes.Add(("GitHub 官方直连", originalUrl, false));
        return routes;
    }

    private static void ExtractZipSafely(string zipPath, string destinationDir)
    {
        string fullDest = Path.GetFullPath(destinationDir);
        if (!fullDest.EndsWith(Path.DirectorySeparatorChar))
        {
            fullDest += Path.DirectorySeparatorChar;
        }

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }

            string targetPath = Path.GetFullPath(Path.Combine(fullDest, entry.FullName));
            if (!targetPath.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("补丁包包含非法路径，已中止解压。");
            }

            string? dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            entry.ExtractToFile(targetPath, overwrite: true);
        }
    }

    private static async Task<string> ComputeFileSha256Async(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        byte[] hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string? ParseSha256Digest(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest)) return null;
        string trimmed = digest.Trim();
        if (trimmed.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed["sha256:".Length..];
        }
        return trimmed.Length == 64 ? trimmed.ToLowerInvariant() : null;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
        }
    }

    private static bool TryParseVersion(string raw, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw)) return false;

        string cleaned = raw.Trim().TrimStart('v', 'V');
        int dashIdx = cleaned.IndexOf('-');
        if (dashIdx > 0)
        {
            cleaned = cleaned[..dashIdx];
        }

        if (!Version.TryParse(cleaned, out var parsed)) return false;
        version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build));
        return true;
    }
}
