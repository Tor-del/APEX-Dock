using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace ApexDock;

internal sealed class UpdateWindow : Window
{
    public UpdateWindow(ReleaseUpdate release, Action skip, Func<Window, Uri, bool>? open = null)
    {
        open ??= ShellLinks.Open;
        Title = L.T("Доступно обновление", "Update available"); Width = 510; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Appearance.StyleWindow(this);
        var panel = new StackPanel { Margin = new Thickness(24) }; Content = panel;
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 20) };
        heading.Children.Add(new Image { Source = new BitmapImage(new Uri("pack://application:,,,/ApexDock;component/Assets/apex-dock.ico")), Width = 48, Height = 48, Margin = new Thickness(0, 0, 14, 0) });
        var text = new StackPanel(); text.Children.Add(new TextBlock { Text = "APEX Dock", FontSize = 24 }); text.Children.Add(new TextBlock { Text = AppInfo.Version.ToString(3) + " → " + release.Version.ToString(3), FontSize = 16, Margin = new Thickness(0, 5, 0, 0) }); heading.Children.Add(text); panel.Children.Add(heading);
        panel.Children.Add(new TextBlock { Text = L.T("Скачайте новую версию с GitHub Releases. После загрузки запустите установщик.", "Download the new version from GitHub Releases. Run the installer after downloading."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 20) });
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right }; panel.Children.Add(actions);
        Button Action(string label, string id, Action action)
        {
            var button = new Button { Content = label, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(6, 6, 0, 0), Focusable = true, IsTabStop = true }; AutomationProperties.SetAutomationId(button, id); button.Click += (_, _) => action(); actions.Children.Add(button); return button;
        }
        Action(L.T("Что нового", "What's new"), "UpdateReleaseNotes", () => open(this, release.Page));
        Action(L.T("Скачать", "Download"), "UpdateDownload", () => { if (open(this, release.Download)) Close(); }).IsDefault = true;
        Action(L.T("Не сейчас", "Not now"), "UpdateLater", Close).IsCancel = true;
        Action(L.T("Пропустить релиз", "Skip release"), "UpdateSkip", () => { skip(); Close(); });
    }
}
