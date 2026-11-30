using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ApexDock;

internal sealed record UpdateProgress(string Message, int? Percent = null);

internal sealed class UpdateInstaller : IDisposable
{
    internal const long MaximumInstallerBytes = 300_000_000;
    private readonly HttpClient http;
    public UpdateInstaller(HttpMessageHandler? handler = null)
    {
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ApexDock/" + AppInfo.Version.ToString(3));
    }

    public async Task<PreparedUpdate> DownloadAsync(ReleaseUpdate release, IProgress<UpdateProgress> progress, CancellationToken cancellation)
    {
        if (!UpdateFeatures.DirectUpdatesEnabled) throw new NotSupportedException("Direct updates are disabled in this build.");
        string name = AppInfo.InstallerName(release.Version);
        if (!UpdateService.TryVersion(release.Tag, out var version) || version != release.Version || !UpdateService.ValidDownload(release.Download.AbsoluteUri, release.Tag, name, out _))
            throw new InvalidDataException(L.T("Неверный адрес обновления.", "Invalid update address."));
        string directory = Path.Combine(Path.GetTempPath(), "ApexDock-Update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromMinutes(10));
            progress.Report(new(L.T("Получение контрольной суммы…", "Fetching checksum…")));
            using var sums = new MemoryStream();
            await DownloadToAsync(new Uri(release.Download, "SHA256SUMS.txt"), sums, 32_768, null, deadline.Token).ConfigureAwait(false);
            string hash = ReadChecksum(Encoding.UTF8.GetString(sums.ToArray()), name);
            string installer = Path.Combine(directory, name);
            await using (var file = new FileStream(installer, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                await DownloadToAsync(release.Download, file, MaximumInstallerBytes, progress, deadline.Token).ConfigureAwait(false);
            progress.Report(new(L.T("Проверка загруженного файла…", "Verifying download…")));
            await using (var file = File.OpenRead(installer))
            {
                string actual = Convert.ToHexString(await SHA256.HashDataAsync(file, deadline.Token).ConfigureAwait(false));
                if (!actual.Equals(hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(L.T("Контрольная сумма установщика не совпала. Повторите загрузку.", "The installer checksum does not match. Please download again."));
            }
            return new PreparedUpdate(directory, installer, hash);
        }
        catch { PreparedUpdate.Clean(directory); throw; }
    }

    private async Task DownloadToAsync(Uri address, Stream destination, long maximum, IProgress<UpdateProgress>? progress, CancellationToken cancellation)
    {
        using var response = await GetAsync(address, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        long? total = response.Content.Headers.ContentLength;
        if (total > maximum) throw new InvalidDataException(L.T("Файл обновления слишком велик.", "The update file is too large."));
        await using var source = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        byte[] buffer = new byte[81920]; long received = 0; int lastPercent = -1;
        progress?.Report(new(L.T("Скачивание обновления…", "Downloading update…")));
        while (true)
        {
            int count = await source.ReadAsync(buffer, cancellation).ConfigureAwait(false);
            if (count == 0) break;
            received += count;
            if (received > maximum) throw new InvalidDataException(L.T("Файл обновления слишком велик.", "The update file is too large."));
            await destination.WriteAsync(buffer.AsMemory(0, count), cancellation).ConfigureAwait(false);
            if (total > 0)
            {
                int percent = (int)Math.Min(100, received * 100 / total.Value);
                if (percent != lastPercent) { lastPercent = percent; progress?.Report(new(L.T("Скачивание обновления…", "Downloading update…"), percent)); }
            }
        }
        if (received == 0 || total.HasValue && received != total.Value) throw new InvalidDataException(L.T("Файл обновления загружен не полностью.", "The update download is incomplete."));
    }

    private async Task<HttpResponseMessage> GetAsync(Uri address, CancellationToken cancellation)
    {
        for (int redirects = 0; redirects <= 5; redirects++)
        {
            var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            var location = response.Headers.Location; response.Dispose();
            if (location is null) break;
            address = new Uri(address, location);
            if (!ValidRedirect(address)) throw new InvalidDataException(L.T("Небезопасное перенаправление загрузки.", "Unsafe download redirect."));
        }
        throw new HttpRequestException(L.T("Не удалось получить файл обновления.", "Unable to retrieve the update file."));
    }

    internal static bool ValidRedirect(Uri uri) => uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
        (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) || uri.Host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase) || uri.Host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase));

    internal static string ReadChecksum(string text, string name)
    {
        string? hash = null;
        foreach (string line in text.Split('\n'))
        {
            var match = Regex.Match(line.Trim(), @"^([0-9a-fA-F]{64}) [ *](.+)$", RegexOptions.CultureInvariant);
            if (!match.Success || match.Groups[2].Value != name) continue;
            if (hash is not null) throw new InvalidDataException("Duplicate installer checksum.");
            hash = match.Groups[1].Value;
        }
        return hash ?? throw new InvalidDataException(L.T("Не найдена контрольная сумма установщика.", "The installer checksum is missing."));
    }

    public void Dispose() => http.Dispose();
}

internal sealed class PreparedUpdate : IDisposable
{
    internal string DirectoryPath { get; }
    internal string InstallerPath { get; }
    private readonly string hash;
    private bool handedOff;
    internal PreparedUpdate(string directory, string installer, string hash) { DirectoryPath = directory; InstallerPath = installer; this.hash = hash; }

    internal static string InstallerArguments(string destination, string language, string log) =>
        "/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /NORESTARTAPPLICATIONS /TASKS=\"\" /LANG=" + (language == "ru" ? "ru" : "en") +
        " /DIR=\"" + Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination)) + "\" /LOG=\"" + Path.GetFullPath(log) + "\"";

    public async Task StartAsync(string executable, string language)
    {
        if (!UpdateFeatures.DirectUpdatesEnabled) throw new NotSupportedException("Direct updates are disabled in this build.");
        string script = Path.Combine(DirectoryPath, "ApplyUpdate.ps1"), ready = Path.Combine(DirectoryPath, "ready");
        using (var resource = typeof(PreparedUpdate).Assembly.GetManifestResourceStream("ApexDock.ApplyUpdate.ps1")!)
        using (var reader = new StreamReader(resource)) await File.WriteAllTextAsync(script, await reader.ReadToEndAsync(), new UTF8Encoding(true));
        using var parent = Process.GetCurrentProcess();
        var config = new
        {
            ProcessId = parent.Id, ProcessStarted = parent.StartTime.ToUniversalTime().Ticks,
            Installer = InstallerPath, Hash = hash, Executable = executable,
            Arguments = InstallerArguments(Path.GetDirectoryName(executable)!, language, Path.Combine(DirectoryPath, "setup.log")),
            FailureMessage = L.T("Не удалось установить обновление. APEX Dock будет запущен снова. Журнал: ", "Unable to install the update. APEX Dock will restart. Log: ")
        };
        await File.WriteAllTextAsync(Path.Combine(DirectoryPath, "update.json"), JsonSerializer.Serialize(config));
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe")) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetTempPath() };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script }) start.ArgumentList.Add(argument);
        using var helper = Process.Start(start) ?? throw new IOException("Unable to start the update helper.");
        try
        {
            var timeout = Stopwatch.StartNew();
            while (!File.Exists(ready))
            {
                if (helper.HasExited || timeout.Elapsed > TimeSpan.FromSeconds(15)) throw new IOException(L.T("Не удалось запустить установку обновления.", "Unable to start update installation."));
                await Task.Delay(100);
            }
            handedOff = true;
        }
        catch { if (!helper.HasExited) { helper.Kill(); await helper.WaitForExitAsync(); } throw; }
    }

    internal static void Clean(string directory)
    {
        try { Directory.Delete(directory, true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Log.Write("Update cleanup: " + error.Message); }
    }
    public void Dispose() { if (!handedOff) Clean(DirectoryPath); }
}
