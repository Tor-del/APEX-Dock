using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ApexDock;

internal static partial class Program
{
    private static IEnumerable<DependencyObject> UpdateLogicalTree(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var descendant in UpdateLogicalTree(child)) yield return descendant;
    }
    private static void PreviewAutomaticUpdate(string output)
    {
        Directory.CreateDirectory(output);
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/ApexDock;component/GlassTheme.xaml") });
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        var release = new ReleaseUpdate("v2.0.0", new Version(2, 0, 0), new Uri(AppInfo.Repository), new Uri(AppInfo.Repository));
        void Capture(Window window, string name)
        {
            window.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(window);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(output, name + ".png")); encoder.Save(file);
        }
        try
        {
            foreach (string language in new[] { "ru", "en" })
            {
                L.SetLanguage(language); Appearance.Apply(new Settings { Theme = "dark", UseSystemAccent = false });
                var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var dialog = new UpdateWindow(release, () => { }, (_, _) => false, async (progress, token) => { progress.Report(new(L.T("Скачивание обновления…", "Downloading update…"), 42)); await pending.Task.WaitAsync(token); }, () => { });
                try
                {
                    dialog.Show(); Pump(100); Capture(dialog, "update-" + language);
                    FindUi<Button>(dialog, "UpdateInstall").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(100); Capture(dialog, "update-" + language + "-downloading");
                    pending.SetException(new IOException(L.T("Ошибка сети.", "Network error."))); Pump(100); Capture(dialog, "update-" + language + "-error");
                }
                finally { dialog.Close(); }
            }
        }
        finally { application.Shutdown(); }
    }

    private sealed class UpdateDownloadHttp : HttpMessageHandler
    {
        public readonly List<Uri> Requests = new();
        public Func<Uri, CancellationToken, Task<HttpResponseMessage>> Response = (_, _) => throw new InvalidOperationException();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Requests.Add(request.RequestUri!);
            return Response(request.RequestUri!, cancellation);
        }
    }
    private sealed class DownloadProgress : IProgress<UpdateProgress>
    {
        public readonly List<UpdateProgress> Values = new();
        public void Report(UpdateProgress value) => Values.Add(value);
    }

    private static async Task CheckAutomaticUpdateDownload()
    {
        var release = new ReleaseUpdate("v2.0.0", new Version(2, 0, 0), new Uri(AppInfo.Repository + "/releases/download/v2.0.0/ApexDock-Setup-2.0.0-x64.exe"), new Uri(AppInfo.Repository));
        string name = AppInfo.InstallerName(release.Version);
        byte[] payload = Encoding.UTF8.GetBytes("installer fixture");
        string hash = Convert.ToHexString(SHA256.HashData(payload));
        var transport = new UpdateDownloadHttp();
        HttpResponseMessage ValidResponse(Uri uri) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(uri.AbsolutePath.EndsWith("SHA256SUMS.txt", StringComparison.Ordinal) ? Encoding.UTF8.GetBytes(hash.ToLowerInvariant() + "  " + name + "\n") : payload) };
        transport.Response = (uri, _) => Task.FromResult(ValidResponse(uri));
        using var installer = new UpdateInstaller(transport);
        var progress = new DownloadProgress();
        if (!UpdateFeatures.DirectUpdatesEnabled)
        {
            bool blocked = false;
            try { using var prepared = await installer.DownloadAsync(release, progress, CancellationToken.None); }
            catch (NotSupportedException) { blocked = true; }
            Check(blocked && transport.Requests.Count == 0, "distribution feature flag blocks direct update downloads before any network request");
            return;
        }
        string directory;
        using (var prepared = await installer.DownloadAsync(release, progress, CancellationToken.None))
        {
            directory = prepared.DirectoryPath;
            Check(File.ReadAllBytes(prepared.InstallerPath).SequenceEqual(payload) && transport.Requests[0].AbsoluteUri == new Uri(release.Download, "SHA256SUMS.txt").AbsoluteUri, "automatic update downloads and verifies the installer against its own release checksum");
            Check(progress.Values.Any(p => p.Percent == 100), "automatic update reports download completion");
        }
        Check(!Directory.Exists(directory), "uncommitted update staging is removed on disposal");
        var before = Directory.GetDirectories(Path.GetTempPath(), "ApexDock-Update-*").OrderBy(p => p).ToArray();
        async Task<bool> Rejected()
        {
            try { using var prepared = await installer.DownloadAsync(release, progress, CancellationToken.None); return false; }
            catch (Exception error) when (error is InvalidDataException or HttpRequestException) { return true; }
        }
        transport.Response = (uri, _) => Task.FromResult(uri.AbsolutePath.EndsWith(".exe", StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 1, 2, 3 }) } : ValidResponse(uri));
        Check(await Rejected(), "automatic update rejects an installer with a mismatched checksum");
        transport.Response = (uri, _) => Task.FromResult(uri.AbsolutePath.EndsWith(".exe", StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.Forbidden) : ValidResponse(uri));
        Check(await Rejected(), "automatic update preserves the running app when downloading fails");
        transport.Response = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("missing checksum") });
        Check(await Rejected(), "automatic update refuses a release with no matching checksum");
        transport.Response = (uri, _) =>
        {
            var response = ValidResponse(uri);
            if (uri.AbsolutePath.EndsWith(".exe", StringComparison.Ordinal)) response.Content.Headers.ContentLength = UpdateInstaller.MaximumInstallerBytes + 1;
            return Task.FromResult(response);
        };
        Check(await Rejected(), "automatic update rejects oversized installers before writing them");
        transport.Response = (uri, _) =>
        {
            var response = ValidResponse(uri);
            if (uri.AbsolutePath.EndsWith(".exe", StringComparison.Ordinal)) response.Content.Headers.ContentLength = payload.Length + 1;
            return Task.FromResult(response);
        };
        Check(await Rejected(), "automatic update rejects incomplete installer downloads");
        transport.Response = (_, _) =>
        {
            var content = new StreamContent(new MemoryStream(new byte[32769])); content.Headers.ContentLength = 1;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        };
        Check(await Rejected(), "automatic update bounds checksum downloads even when Content-Length is misleading");
        transport.Response = (_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Redirect); response.Headers.Location = new Uri("https://untrusted.example/setup.exe"); return Task.FromResult(response);
        };
        Check(await Rejected(), "automatic update refuses redirects outside GitHub download hosts");
        transport.Response = (uri, _) =>
        {
            if (uri.Host == "github.com") { var response = new HttpResponseMessage(HttpStatusCode.Redirect); response.Headers.Location = new Uri("https://release-assets.githubusercontent.com/asset" + (uri.AbsolutePath.EndsWith(".exe", StringComparison.Ordinal) ? ".exe" : "/SHA256SUMS.txt") + "?token=fixture"); return Task.FromResult(response); }
            return Task.FromResult(ValidResponse(uri));
        };
        using (var prepared = await installer.DownloadAsync(release, progress, CancellationToken.None)) Check(File.Exists(prepared.InstallerPath), "automatic update follows GitHub HTTPS asset redirects");
        transport.Response = async (_, token) => { await Task.Delay(Timeout.Infinite, token); return ValidResponse(release.Download); };
        using (var cancel = new CancellationTokenSource(30))
        {
            bool cancelled = false;
            try { using var prepared = await installer.DownloadAsync(release, progress, cancel.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "automatic update download can be cancelled before the app closes");
        }
        Check(Directory.GetDirectories(Path.GetTempPath(), "ApexDock-Update-*").OrderBy(p => p).SequenceEqual(before), "failed and cancelled update downloads leave no partial installers");
        Check(new[] { "http://github.com/file", "https://github.com.evil.example/file", "https://user@github.com/file", "https://github.com:444/file" }.All(value => !UpdateInstaller.ValidRedirect(new Uri(value))), "automatic update redirect validation rejects insecure and misleading URLs");
        string arguments = PreparedUpdate.InstallerArguments(@"C:\Users\Test User\APEX Dock\", "ru", @"C:\Temp\Update Logs\setup.log");
        Check(arguments.Contains("/DIR=\"C:\\Users\\Test User\\APEX Dock\"") && arguments.Contains("/TASKS=\"\"") && arguments.Contains("/LANG=ru") && arguments.Contains("/NORESTART") && arguments.Contains("/VERYSILENT"), "automatic installation targets the current folder silently with preserved language and no clean-install task");
    }

    private static void CheckAutomaticUpdateWindow()
    {
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        try
        {
            var release = new ReleaseUpdate("v2.0.0", new Version(2, 0, 0), new Uri(AppInfo.Repository + "/releases/download/v2.0.0/ApexDock-Setup-2.0.0-x64.exe"), new Uri(AppInfo.Repository));
            IEnumerable<Button> Buttons(UpdateWindow window) => UpdateLogicalTree(window).OfType<Button>();
            Button Button(UpdateWindow window, string id) => Buttons(window).Single(b => AutomationProperties.GetAutomationId(b) == id);
            var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); int installs = 0, shutdowns = 0;
            var dialog = new UpdateWindow(release, () => { }, install: (_, _) => { installs++; return pending.Task; }, shutdown: () => shutdowns++);
            if (!UpdateFeatures.DirectUpdatesEnabled)
            {
                Check(!Buttons(dialog).Any(b => AutomationProperties.GetAutomationId(b) is "UpdateInstall" or "UpdateDownload") && Button(dialog, "UpdateReleaseNotes").IsEnabled && Button(dialog, "UpdateLater").IsEnabled, "distribution feature flag hides automatic installation and manual download while retaining notes and dismissal");
                dialog.Close(); return;
            }
            Check(Button(dialog, "UpdateInstall").Style == dialog.FindResource("PrimaryButton") && Button(dialog, "UpdateInstall").IsDefault, "automatic installation is the primary action and responds to Enter");
            Button(dialog, "UpdateInstall").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Button(dialog, "UpdateInstall").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(installs == 1 && !Button(dialog, "UpdateDownload").IsEnabled && Button(dialog, "UpdateLater").IsEnabled && shutdowns == 0, "automatic update prevents duplicate installs and keeps the app running during download");
            pending.SetException(new IOException("download fixture failure")); Pump(50);
            var status = ((StackPanel)dialog.Content).Children.OfType<TextBlock>().Single(t => AutomationProperties.GetAutomationId(t) == "UpdateInstallStatus");
            Check(Button(dialog, "UpdateInstall").IsEnabled && status.Text.Contains("download fixture failure") && shutdowns == 0, "automatic update errors keep the dialog usable for retry or manual download");
            dialog.Close();
            dialog = new UpdateWindow(release, () => { }, install: (_, _) => Task.CompletedTask, shutdown: () => shutdowns++);
            Button(dialog, "UpdateInstall").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(shutdowns == 1, "automatic update shuts down only after the installer handoff succeeds"); dialog.Close();
            dialog = new UpdateWindow(release, () => { }, install: async (_, token) => { await Task.Delay(Timeout.Infinite, token); }, shutdown: () => shutdowns++);
            Button(dialog, "UpdateInstall").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent)); dialog.Close(); Pump(50);
            Check(shutdowns == 1, "closing the update dialog cancels downloading without shutting down the dock");
        }
        finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
    }
}
