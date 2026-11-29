using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace ApexDock;

internal sealed class SoundPicker : StackPanel
{
    public SoundPicker(string title, string id, string initial, Action<string> changed, double initialVolume = 70, Action<double>? volumeChanged = null)
    {
        Margin = new Thickness(0, 0, 0, 20); HorizontalAlignment = HorizontalAlignment.Stretch;
        Children.Add(new TextBlock { Text = title, Margin = new Thickness(0, 0, 0, 8) });
        var keys = new List<string> { "none", "system", "chime", "bell" };
        var names = new List<string> { L.T("Без звука", "Silent"), L.T("Системный", "System"), L.T("Мягкий сигнал", "Chime"), L.T("Звонок", "Bell") };
        if (initial.StartsWith("file:", StringComparison.Ordinal)) { keys.Add(initial); names.Add(L.T("Свой WAV", "Custom WAV")); }
        var combo = new ComboBox { ItemsSource = names, SelectedIndex = Math.Max(0, keys.IndexOf(initial)), MinHeight = 36 };
        AutomationProperties.SetAutomationId(combo, id); Children.Add(combo);
        combo.SetBinding(WidthProperty, new System.Windows.Data.Binding("ActualWidth") { Source = this });
        string kind = id == "AlarmSound" ? "alarm" : "timer";
        var volumeLabel = new TextBlock { Text = L.T("Громкость", "Volume") + $" · {initialVolume:0}%", Margin = new Thickness(0, 12, 0, 4) }; Children.Add(volumeLabel);
        var volume = new Slider { Minimum = 0, Maximum = 100, Value = Math.Clamp(initialVolume, 0, 100), TickFrequency = 1, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true };
        AutomationProperties.SetAutomationId(volume, id + "Volume"); Children.Add(volume);
        volume.ValueChanged += (_, e) => { volumeLabel.Text = L.T("Громкость", "Volume") + $" · {e.NewValue:0}%"; ReminderAudio.UpdateVolume(kind, e.NewValue); volumeChanged?.Invoke(e.NewValue); };
        combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0) changed(keys[combo.SelectedIndex]); };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) }; Children.Add(actions);
        Button Button(string text, string name) { var button = new Button { Content = text, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 6, 0), Focusable = true, IsTabStop = true }; AutomationProperties.SetAutomationId(button, name); actions.Children.Add(button); return button; }
        Button(L.T("Прослушать", "Preview"), id + "Preview").Click += (_, _) => ReminderAudio.Preview(keys[combo.SelectedIndex], volume.Value, kind);
        Button(L.T("Стоп", "Stop"), id + "Stop").Click += (_, _) => ReminderAudio.StopPreview();
        Button(L.T("WAV…", "WAV…"), id + "Browse").Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "WAV|*.wav", CheckFileExists = true };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                string selection = ReminderAudio.ImportWave(dialog.FileName);
                combo.ItemsSource = null;
                if (keys.Count > 4) { keys.RemoveAt(4); names.RemoveAt(4); }
                keys.Add(selection); names.Add(Path.GetFileName(dialog.FileName)); combo.ItemsSource = names; combo.SelectedIndex = 4;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { MessageBox.Show(Window.GetWindow(this), e.Message, title); }
        };
        Unloaded += (_, _) => ReminderAudio.StopPreview();
    }
}
