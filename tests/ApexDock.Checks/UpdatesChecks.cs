using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ApexDock;

internal static partial class Program
{
    private static string ReleaseJson(string tag = "v2.0.0", bool draft = false, bool prerelease = false, string? file = null, string? url = null)
    {
        file ??= "ApexDock-Setup-2.0.0-x64.exe"; url ??= AppInfo.Repository + "/releases/download/" + tag + "/" + file;
        return JsonSerializer.Serialize(new { tag_name = tag, draft, prerelease, assets = new[] { new { name = file, browser_download_url = url } } });
    }
    private sealed class TestHttp : HttpMessageHandler
    {
        public int Calls; public bool Headers;
        public Func<CancellationToken, Task<HttpResponseMessage>> Response = _ => Task.FromResult(JsonResponse(ReleaseJson()));
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++; Headers = request.Headers.UserAgent.ToString() == "ApexDock/" + AppInfo.Version.ToString(3) && request.Headers.Accept.ToString() == "application/vnd.github+json" && request.RequestUri!.AbsoluteUri == "https://api.github.com/repos/Tor-del/APEX-Dock/releases/latest";
            return Response(token);
        }
    }
    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    private static async Task CheckUpdateProtocol()
    {
        var installed = new Version(1, 5, 0);
        ReleaseUpdate? Parse(string json) => UpdateService.Parse(Encoding.UTF8.GetBytes(json), installed);
        Check(Parse(ReleaseJson()) is { Version.Major: 2 }, "update parser finds a newer stable release with the exact installer");
        Check(Parse(ReleaseJson("V2.0.0"))?.Tag == "V2.0.0", "release versions accept an uppercase V prefix");
        Check(new[] { "v1.5.0", "v1.4.9", "v2.0.0-beta", "v2.0", "v2.0.0.1", "v999999999999999999.0.0" }.All(tag => Parse(ReleaseJson(tag)) is null), "current, older, malformed and prerelease tags are ignored");
        Check(Parse(ReleaseJson(draft: true)) is null && Parse(ReleaseJson(prerelease: true)) is null, "draft and prerelease releases are ignored");
        Check(Parse(ReleaseJson(file: "ApexDock-Portable-2.0.0-x64.zip")) is null && Parse(ReleaseJson(file: "apexdock-setup-2.0.0-x64.exe")) is null, "update requires the exact case-sensitive Setup x64 filename");
        string expected = AppInfo.Repository + "/releases/download/v2.0.0/ApexDock-Setup-2.0.0-x64.exe";
        Check(new[] { expected.Replace("https:", "http:"), expected.Replace("github.com", "github.com.evil.example"), expected.Replace("Tor-del/APEX-Dock", "other/repo"), expected.Replace("v2.0.0", "v3.0.0"), expected + "?x=1", expected + "#fragment", expected.Replace("github.com/", "user@github.com/"), expected.Replace("github.com/", "github.com:444/") }.All(url => Parse(ReleaseJson(url: url)) is null), "foreign, insecure or mismatched installer URLs are rejected");
        Check(UpdateService.TryVersion("v2.10.0", out var newer) && newer > new Version(2, 9, 99), "versions are compared numerically rather than lexically");
        var transport = new TestHttp(); using (var client = new UpdateService(transport))
        {
            Check((await client.CheckAsync(installed, CancellationToken.None)).Status == UpdateStatus.Available && transport.Headers, "HTTP check sends the versioned User-Agent and GitHub Accept headers");
            transport.Response = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            Check((await client.CheckAsync(installed, CancellationToken.None)).Status == UpdateStatus.Current, "GitHub 404 means no available update");
            transport.Response = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            Check((await client.CheckAsync(installed, CancellationToken.None)).Status == UpdateStatus.Error, "HTTP errors are returned for manual presentation");
            transport.Response = _ => Task.FromResult(JsonResponse("not json"));
            Check((await client.CheckAsync(installed, CancellationToken.None)).Status == UpdateStatus.Error, "invalid JSON is handled without crashing");
            transport.Response = _ => Task.FromResult(JsonResponse(new string('x', UpdateService.MaximumJsonBytes + 1)));
            Check((await client.CheckAsync(installed, CancellationToken.None)).Status == UpdateStatus.Error, "declared oversized JSON is rejected");
            transport.Response = _ => { var content = new StreamContent(new MemoryStream(new byte[UpdateService.MaximumJsonBytes + 8192])); content.Headers.ContentLength = 1; return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }); };
            Check((await client.CheckAsync(installed, CancellationToken.None)).Status == UpdateStatus.Error, "stream reading enforces the byte limit even with a misleading Content-Length");
            var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            transport.Response = _ => pending.Task; int calls = transport.Calls;
            var first = client.CheckAsync(installed, CancellationToken.None);
            Check((await client.CheckAsync(installed, CancellationToken.None)).Status == UpdateStatus.Busy && transport.Calls == calls + 1, "repeated checks never start simultaneous HTTP requests");
            pending.SetResult(JsonResponse(ReleaseJson())); await first;
            transport.Response = _ => Task.FromResult(JsonResponse(ReleaseJson()));
            Check((await client.CheckAsync(installed, CancellationToken.None)).Status == UpdateStatus.Available, "another check is allowed after the previous request completes");
        }
        var delay = new TestHttp { Response = async token => { await Task.Delay(Timeout.Infinite, token); return JsonResponse("{}"); } };
        using (var client = new UpdateService(delay)) using (var cancel = new CancellationTokenSource(30)) Check((await client.CheckAsync(installed, cancel.Token)).Status == UpdateStatus.Cancelled, "closing cancellation is handled without an error result");
        using (var client = new UpdateService(new TestHttp { Response = async token => { await Task.Delay(Timeout.Infinite, token); return JsonResponse("{}"); } }, TimeSpan.FromMilliseconds(30))) Check((await client.CheckAsync(installed, CancellationToken.None)).Status == UpdateStatus.Error, "a request deadline produces a timeout result");
        var settings = new Settings { SkippedReleaseTag = "v2.0.0" }; settings = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(settings))!;
        Check(settings.SkippedReleaseTag == "v2.0.0" && settings.SkippedReleaseTag != "v2.0.1", "skipping persists the exact tag without suppressing the next version");
        L.SetLanguage("ru"); var timer = new Reminder { TimerDuration = TimeSpan.FromMinutes(20), Due = DateTimeOffset.Now.AddMinutes(20) }; timer.AssignDefaultName(DateTimeOffset.Now);
        var alarm = new Reminder { Kind = "alarm", Due = new DateTimeOffset(DateTime.Today.AddHours(8.5)) }; alarm.AssignDefaultName(DateTimeOffset.Now);
        Check(timer.Label == "Через 20 мин" && alarm.Label == "08:30", "unnamed timers and alarms get duration and scheduled-time names");
        timer.Label = "Tea"; timer.AssignDefaultName(DateTimeOffset.Now); Check(timer.Label == "Tea", "an explicit reminder name is retained");
    }
}
