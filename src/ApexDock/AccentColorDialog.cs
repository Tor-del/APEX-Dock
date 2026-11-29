using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ModernWpf;
using ModernWpf.Controls;

namespace ApexDock;

internal sealed class AccentColorDialog : Window
{
    private static bool resourcesInitialized;
    public AccentColorDialog(Color initial, Action<Color> preview)
    {
        Title = L.T("Цвет акцента", "Accent color"); Width = 420; SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Max(400, SystemParameters.WorkArea.Height - 40); ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Appearance.StyleWindow(this);
        if (!resourcesInitialized)
        {
            var theme = new ThemeResources();
            Application.Current.Resources.MergedDictionaries.Insert(0, theme);
            Application.Current.Resources.MergedDictionaries.Insert(1, new XamlControlsResources());
            theme.BeginInit(); theme.EndInit();
            resourcesInitialized = true;
        }
        ThemeManager.SetRequestedTheme(this, Appearance.Dark ? ElementTheme.Dark : ElementTheme.Light);
        Language = System.Windows.Markup.XmlLanguage.GetLanguage(L.Culture.Name);
        var root = new Grid { Margin = new Thickness(24) }; Content = root;
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(new TextBlock { Text = Title, FontSize = 23, Margin = new Thickness(0, 0, 0, 18) });
        var picker = new ColorPicker { Color = initial, PreviousColor = initial, IsAlphaEnabled = false, IsAlphaSliderVisible = false, IsAlphaTextInputVisible = false, IsColorChannelTextInputVisible = true, IsHexInputVisible = true, IsMoreButtonVisible = false, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetAutomationId(picker, "AccentColorPicker");
        picker.ColorChanged += (_, e) => preview(Color.FromRgb(e.NewColor.R, e.NewColor.G, e.NewColor.B));
        var scroll = new ScrollViewer { Content = picker, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Grid.SetRow(scroll, 1); root.Children.Add(scroll);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        var cancel = new Button { Content = L.T("Отмена", "Cancel"), IsCancel = true, Padding = new Thickness(16, 9, 16, 9), Margin = new Thickness(0, 0, 8, 0) };
        var apply = new Button { Content = L.T("Применить", "Apply"), IsDefault = true, Padding = new Thickness(16, 9, 16, 9) };
        AutomationProperties.SetAutomationId(cancel, "CancelAccentColor"); AutomationProperties.SetAutomationId(apply, "ApplyAccentColor");
        cancel.Click += (_, _) => DialogResult = false; apply.Click += (_, _) => DialogResult = true;
        actions.Children.Add(cancel); actions.Children.Add(apply); Grid.SetRow(actions, 2); root.Children.Add(actions);
        Closed += (_, _) => { if (DialogResult != true) preview(initial); };
    }
}
