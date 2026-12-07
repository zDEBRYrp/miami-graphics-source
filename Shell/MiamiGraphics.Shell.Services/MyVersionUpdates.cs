using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MiamiGraphics.Bridge;

namespace MiamiGraphics.Shell.Services;

internal static class MyVersionUpdates
{
    private const string Api = "https://api.github.com/repos/zDEBRYrp/miami-graphics-source/releases?per_page=100";
    private static readonly Regex TagPattern = new Regex(@"^v(?<version>\d+\.\d+\.\d+(?:\.\d+)?)-my-version$", RegexOptions.CultureInvariant);
    private static readonly HttpClient Http = CreateClient();
    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MiamiGraphics-MyVersion-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
    private sealed record Release(string Version, Version Parsed, string Url, string Sha256, long Size, string Notes, DateTime? Published);
    private static async Task<Release?> FindAsync()
    {
        using var document = JsonDocument.Parse(await Http.GetStringAsync(Api));
        Release? newest = null;
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.GetProperty("draft").GetBoolean()) continue;
            string tag = item.GetProperty("tag_name").GetString() ?? "";
            Match match = TagPattern.Match(tag);
            if (!match.Success || !Version.TryParse(match.Groups["version"].Value, out var version)) continue;
            foreach (var asset in item.GetProperty("assets").EnumerateArray())
            {
                string expected = $"MiamiGraphics-{version}-my-version-Setup.exe";
                string name = asset.GetProperty("name").GetString() ?? "";
                if (!string.Equals(name, expected, StringComparison.Ordinal)) continue;
                string url = asset.GetProperty("browser_download_url").GetString() ?? "";
                string expectedUrl = $"https://github.com/zDEBRYrp/miami-graphics-source/releases/download/{tag}/{expected}";
                if (!string.Equals(url, expectedUrl, StringComparison.Ordinal)) continue;
                string digest = asset.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
                if (!Regex.IsMatch(digest, "^sha256:[0-9a-fA-F]{64}$")) continue;
                long size = asset.GetProperty("size").GetInt64();
                if (size <= 0 || size > 1_000_000_000) continue;
                string notes = item.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String ? body.GetString() ?? "" : "";
                DateTime? published = item.TryGetProperty("published_at", out var date) && date.ValueKind == JsonValueKind.String && date.TryGetDateTime(out var dt) ? dt : null;
                var candidate = new Release(match.Groups["version"].Value, version, url, digest.Substring(7), size, notes, published);
                if (newest == null || candidate.Parsed > newest.Parsed) newest = candidate;
            }
        }
        return newest;
    }
    private static Version Normalize(Version value) => new Version(value.Major, value.Minor, Math.Max(0, value.Build), Math.Max(0, value.Revision));
    public static async Task<AppUpdateInfoDto> CheckAsync(string current)
    {
        try
        {
            var release = await FindAsync();
            bool available = release != null && Version.TryParse(current, out var installed) && Normalize(release.Parsed) > Normalize(installed);
            return new AppUpdateInfoDto(available, false, current, release?.Version, release?.Url, release?.Notes, release?.Size, release?.Sha256, release?.Published);
        }
        catch (Exception ex) { return new AppUpdateInfoDto(false, false, current, null, null, null, null, null, null, ex.Message); }
    }
    public static async Task<AppUpdateInstallResultDto> InstallAsync(string version, string current)
    {
        string? path = null;
        try
        {
            var release = await FindAsync();
            if (release == null || release.Version != version || !Version.TryParse(current, out var installed) || Normalize(release.Parsed) <= Normalize(installed))
                return new AppUpdateInstallResultDto(false, "Подходящий новый релиз my-version не найден.", null);
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "updates");
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, $"MiamiGraphics-{release.Version}-my-version-Setup.exe");
            string temp = path + ".download";
            try
            {
                using (var response = await Http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();
                    using var input = await response.Content.ReadAsStreamAsync();
                    using var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None);
                    await input.CopyToAsync(output);
                }
                using (var file = File.OpenRead(temp))
                {
                    if (file.Length != release.Size || !Convert.ToHexString(await SHA256.HashDataAsync(file)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Размер или SHA-256 установщика не совпадает с GitHub.");
                }
                File.Move(temp, path, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            var process = Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true, WorkingDirectory = dir });
            if (process == null) throw new InvalidOperationException("Не удалось запустить установщик.");
            return new AppUpdateInstallResultDto(true, null, path);
        }
        catch (Exception ex) { return new AppUpdateInstallResultDto(false, ex.Message, path); }
    }
}
