using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace ApexDock;

internal sealed class UpdateWindow : Window
{
    public UpdateWindow(ReleaseUpdate release, Action skip, Func<Window, Uri, bool>? open = null, Func<IProgress<UpdateProgress>, CancellationToken, Task>? install = null, Action? shutdown = null)
    {
        open ??= ShellLinks.Open;
        Title = L.T("Доступно обновление", "Update available"); Width = 510; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Appearance.StyleWindow(this);
        var panel = new StackPanel { Margin = new Thickness(24) }; Content = panel;
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 20) };
        heading.Children.Add(new Image { Source = new BitmapImage(new Uri("pack://application:,,,/ApexDock;component/Assets/apex-dock.ico")), Width = 48, Height = 48, Margin = new Thickness(0, 0, 14, 0) });
        var text = new StackPanel(); text.Children.Add(new TextBlock { Text = "APEX Dock", FontSize = 24 }); text.Children.Add(new TextBlock { Text = AppInfo.Version.ToString(3) + " → " + release.Version.ToString(3), FontSize = 16, Margin = new Thickness(0, 5, 0, 0) }); heading.Children.Add(text); panel.Children.Add(heading);
        panel.Children.Add(new TextBlock { Text = UpdateFeatures.DirectUpdatesEnabled ? L.T("Установите обновление автоматически. APEX Dock закроется и запустится снова — ваши настройки сохранятся.", "Install the update automatically. APEX Dock will close and restart, keeping your settings.") : L.T("Доступна новая версия APEX Dock. Посмотрите список изменений.", "A new version of APEX Dock is available. See what's new."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 20) });
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetAutomationId(status, "UpdateInstallStatus"); panel.Children.Add(status);
        var progressBar = new ProgressBar { Height = 5, Maximum = 100, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 12) }; panel.Children.Add(progressBar);
        var actions = new StackPanel(); panel.Children.Add(actions);
        var secondary = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        secondary.ColumnDefinitions.Add(new ColumnDefinition()); secondary.ColumnDefinitions.Add(new ColumnDefinition());
        var footer = new Grid { Margin = new Thickness(0, 20, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition()); footer.ColumnDefinitions.Add(new ColumnDefinition());
        var separator = new Border { Height = 1, Margin = new Thickness(0, 20, 0, 0) }; separator.SetResourceReference(Border.BackgroundProperty, "BorderBrush");
        var buttons = new List<Button>();
        Button Action(string label, string id, Action action)
        {
            var button = new Button { Content = label, Padding = new Thickness(12, 10, 12, 10), Focusable = true, IsTabStop = true }; AutomationProperties.SetAutomationId(button, id); button.Click += (_, _) => action(); buttons.Add(button); return button;
        }
        var notes = Action(L.T("Что нового", "What's new"), "UpdateReleaseNotes", () => open(this, release.Page));
        secondary.Children.Add(notes);
        if (UpdateFeatures.DirectUpdatesEnabled)
        {
            notes.Margin = new Thickness(0, 0, 5, 0);
            var download = Action(L.T("Скачать вручную", "Download manually"), "UpdateDownload", () => { if (open(this, release.Download)) Close(); });
            download.Margin = new Thickness(5, 0, 0, 0); Grid.SetColumn(download, 1); secondary.Children.Add(download);
        }
        else Grid.SetColumnSpan(notes, 2);
        var later = Action(L.T("Не сейчас", "Not now"), "UpdateLater", Close); later.IsCancel = true;
        later.Margin = new Thickness(5, 0, 0, 0); Grid.SetColumn(later, 1); footer.Children.Add(later);
        var skipButton = Action(L.T("Пропустить релиз", "Skip release"), "UpdateSkip", () => { skip(); Close(); });
        skipButton.Style = (Style)FindResource("PlainClockButton"); skipButton.SetResourceReference(Control.ForegroundProperty, "MutedBrush");
        skipButton.HorizontalAlignment = HorizontalAlignment.Left; skipButton.Padding = new Thickness(0, 10, 8, 10); footer.Children.Add(skipButton);
        bool busy = false, handingOff = false, closed = false;
        var cancellation = new CancellationTokenSource();
        Closing += (_, e) => { if (handingOff) e.Cancel = true; };
        Closed += (_, _) => { closed = true; cancellation.Cancel(); cancellation.Dispose(); };
        async Task InstallDefault(IProgress<UpdateProgress> progress, CancellationToken token)
        {
            using var service = new UpdateInstaller();
            using var prepared = await service.DownloadAsync(release, progress, token);
            token.ThrowIfCancellationRequested();
            handingOff = true; later.IsEnabled = false;
            status.Text = L.T("Установка обновления… APEX Dock сейчас перезапустится.", "Installing update… APEX Dock will restart now.");
            await prepared.StartAsync(Environment.ProcessPath ?? throw new InvalidOperationException("Unable to locate APEX Dock."), L.Language);
        }
        install ??= InstallDefault;
        shutdown ??= () => Application.Current.Shutdown();
        async Task Install()
        {
            if (busy) return;
            busy = true;
            foreach (var button in buttons) button.IsEnabled = ReferenceEquals(button, later);
            later.Content = L.T("Отменить загрузку", "Cancel download");
            status.Visibility = progressBar.Visibility = Visibility.Visible; progressBar.IsIndeterminate = true;
            status.Text = L.T("Подготовка обновления…", "Preparing update…");
            var progress = new Progress<UpdateProgress>(value =>
            {
                if (closed || !busy || handingOff) return;
                status.Text = value.Message + (value.Percent is int percent ? " " + percent + "%" : "");
                progressBar.IsIndeterminate = value.Percent is null;
                if (value.Percent is int amount) progressBar.Value = amount;
            });
            try
            {
                await install(progress, cancellation.Token);
                // Allow the normal shutdown path to save settings and release the instance mutex.
                handingOff = false;
                shutdown();
            }
            catch (OperationCanceledException)
            {
                if (!closed) status.Text = L.T("Загрузка прервана. Повторите попытку.", "The download was interrupted. Please try again.");
            }
            catch (Exception error)
            {
                Log.Write("Automatic update: " + error);
                if (!closed) status.Text = L.T("Не удалось установить обновление. Повторите попытку или скачайте установщик вручную.", "Unable to install the update. Try again or download the installer manually.") + "\n" + error.Message;
            }
            finally
            {
                handingOff = false; busy = false;
                if (!closed)
                {
                    progressBar.Visibility = Visibility.Collapsed;
                    foreach (var button in buttons) button.IsEnabled = true;
                    later.Content = L.T("Не сейчас", "Not now");
                }
            }
        }
        if (UpdateFeatures.DirectUpdatesEnabled)
        {
            var automatic = Action(L.T("Скачать и установить", "Download and install"), "UpdateInstall", () => { _ = Install(); });
            automatic.IsDefault = true; automatic.Style = (Style)FindResource("PrimaryButton"); automatic.MinHeight = 44;
            actions.Children.Add(automatic);
        }
        actions.Children.Add(secondary); actions.Children.Add(separator); footer.Margin = new Thickness(0, 12, 0, 0); actions.Children.Add(footer);
    }
}
