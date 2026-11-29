using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ApexDock;

internal sealed record ReleaseUpdate(string Tag, Version Version, Uri Download, Uri Page);
internal enum UpdateStatus { Available, Current, Error, Cancelled, Busy }
internal sealed record UpdateResult(UpdateStatus Status, ReleaseUpdate? Release = null, string? Error = null);

internal sealed class UpdateService : IDisposable
{
    internal const int MaximumJsonBytes = 2_000_000;
    private readonly HttpClient http;
    private readonly TimeSpan timeout;
    private int checking;
    public UpdateService(HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false });
        http.Timeout = Timeout.InfiniteTimeSpan; this.timeout = timeout ?? TimeSpan.FromSeconds(12);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ApexDock/" + AppInfo.Version.ToString(3));
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }
    public async Task<UpdateResult> CheckAsync(Version installed, CancellationToken cancellation)
    {
        if (Interlocked.CompareExchange(ref checking, 1, 0) != 0) return new(UpdateStatus.Busy);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation); deadline.CancelAfter(timeout);
        try
        {
            using var response = await http.GetAsync("https://api.github.com/repos/Tor-del/APEX-Dock/releases/latest", HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound) return new(UpdateStatus.Current);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaximumJsonBytes) throw new InvalidDataException(L.T("Ответ GitHub слишком велик.", "The GitHub response is too large."));
            using var source = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var data = new MemoryStream(); var buffer = new byte[8192];
            while (true)
            {
                int count = await source.ReadAsync(buffer, deadline.Token).ConfigureAwait(false); if (count == 0) break;
                if (data.Length + count > MaximumJsonBytes) throw new InvalidDataException(L.T("Ответ GitHub слишком велик.", "The GitHub response is too large."));
                data.Write(buffer, 0, count);
            }
            var release = Parse(data.ToArray(), installed);
            return release is null ? new(UpdateStatus.Current) : new(UpdateStatus.Available, release);
        }
        catch (OperationCanceledException) { return cancellation.IsCancellationRequested ? new(UpdateStatus.Cancelled) : new(UpdateStatus.Error, Error: L.T("Превышено время ожидания: 12 секунд.", "The request timed out after 12 seconds.")); }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or JsonException) { return new(UpdateStatus.Error, Error: error.Message); }
        finally { Volatile.Write(ref checking, 0); }
    }
    internal static bool TryVersion(string? tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (tag is null || !Regex.IsMatch(tag, @"^[vV]?\d+\.\d+\.\d+$", RegexOptions.CultureInvariant)) return false;
        return Version.TryParse(tag.TrimStart('v', 'V'), out version!) && version.Build >= 0 && version.Revision == -1;
    }
    internal static ReleaseUpdate? Parse(byte[] bytes, Version installed)
    {
        using var document = JsonDocument.Parse(bytes); var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException(L.T("Неверный ответ GitHub.", "Invalid GitHub response."));
        if (!root.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False || !root.TryGetProperty("prerelease", out var preview) || preview.ValueKind != JsonValueKind.False) return null;
        string? tag = String(root, "tag_name"); if (!TryVersion(tag, out var version) || version <= installed) return null;
        string name = AppInfo.InstallerName(version);
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var asset in assets.EnumerateArray())
        {
            if (String(asset, "name") != name || !ValidDownload(String(asset, "browser_download_url"), tag!, name, out var download)) continue;
            return new ReleaseUpdate(tag!, version, download!, new Uri(AppInfo.Repository + "/releases/tag/" + Uri.EscapeDataString(tag!)));
        }
        return null;
    }
    private static string? String(JsonElement item, string property) => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    internal static bool ValidDownload(string? value, string tag, string file, out Uri? uri)
    {
        uri = null;
        return Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.Scheme == "https" && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) && uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 && uri.AbsolutePath == "/Tor-del/APEX-Dock/releases/download/" + Uri.EscapeDataString(tag) + "/" + Uri.EscapeDataString(file);
    }
    public void Dispose() => http.Dispose();
}
