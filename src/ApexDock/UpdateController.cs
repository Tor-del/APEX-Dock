using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace ApexDock;

internal sealed class UpdateController : IDisposable
{
    private readonly Settings settings;
    private readonly Func<Window?> owner;
    private readonly UpdateService service;
    private readonly CancellationTokenSource closing = new();
    private readonly Dispatcher dispatcher = Application.Current.Dispatcher;
    private bool dialogOpen;
    private bool disposed;
    private ReleaseUpdate? pending;
    private bool pendingManual;
    public bool IsChecking { get; private set; }
    public event Action? StateChanged;
    public UpdateController(Settings settings, Func<Window?> owner, UpdateService? service = null) { this.settings = settings; this.owner = owner; this.service = service ?? new(); }
    public Task CheckAsync(bool manual)
    {
        if (closing.IsCancellationRequested || dispatcher.HasShutdownStarted) return Task.CompletedTask;
        return dispatcher.InvokeAsync(() => CheckOnDispatcherAsync(manual)).Task.Unwrap();
    }
    private async Task CheckOnDispatcherAsync(bool manual)
    {
        if (IsChecking || dialogOpen || closing.IsCancellationRequested) return;
        IsChecking = true; StateChanged?.Invoke();
        try
        {
            var result = await service.CheckAsync(AppInfo.Version, closing.Token);
            if (closing.IsCancellationRequested) return;
            if (result.Release is { } release)
            {
                if (!manual && settings.SkippedReleaseTag == release.Tag) return;
                pending = release; pendingManual = manual; TryPresent();
            }
            else if (manual && result.Status is UpdateStatus.Current or UpdateStatus.Error && owner() is { } window)
            {
                string message = result.Status == UpdateStatus.Current ? L.T("Установлена актуальная версия", "The installed version is up to date") : L.T("Не удалось проверить обновления", "Unable to check for updates") + "\n\n" + result.Error;
                dialogOpen = true;
                try { new NoticeWindow("APEX Dock", message) { Owner = window, ShowActivated = window.IsActive }.ShowDialog(); }
                finally { dialogOpen = false; }
            }
        }
        finally { IsChecking = false; StateChanged?.Invoke(); }
    }
    public void TryPresent()
    {
        if (dialogOpen || closing.IsCancellationRequested || pending is null || owner() is not { } window) return;
        var release = pending; pending = null;
        if (!pendingManual && settings.SkippedReleaseTag == release.Tag) return;
        dialogOpen = true;
        try { new UpdateWindow(release, () => { settings.SkippedReleaseTag = release.Tag; settings.Save(); }) { Owner = window, ShowActivated = window.IsActive }.ShowDialog(); }
        finally { dialogOpen = false; }
    }
    public void Dispose() { if (disposed) return; disposed = true; closing.Cancel(); service.Dispose(); closing.Dispose(); }
}
