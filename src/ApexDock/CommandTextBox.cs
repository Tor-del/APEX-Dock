using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ApexDock;

internal sealed class CommandTextBox : TextBox
{
    private string accepted = "";
    private int acceptedCaret;
    private bool restoring;
    public event Action? Rejected;
    public CommandTextBox()
    {
        MaxLength = 160; AllowDrop = false;
        Style = (Style)FindResource(typeof(TextBox));
        SelectionChanged += (_, _) => { if (!restoring && Text == accepted) acceptedCaret = CaretIndex; };
        PreviewTextInput += (_, e) =>
        {
            string candidate = Text.Remove(SelectionStart, SelectionLength).Insert(SelectionStart, e.Text);
            string clean = Clean(candidate);
            if (candidate == clean && ReminderCommands.IsAllowedPrefix(candidate)) return;
            e.Handled = true;
            if (ReminderCommands.IsAllowedPrefix(clean)) Accept(clean, Clean(candidate[..(SelectionStart + e.Text.Length)]).Length);
            else Rejected?.Invoke();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Space && !Allowed(" ")) { e.Handled = true; Rejected?.Invoke(); } };
        DataObject.AddPastingHandler(this, (_, e) =>
        {
            string? text = e.DataObject.GetData(DataFormats.UnicodeText) as string ?? e.DataObject.GetData(DataFormats.Text) as string;
            if (text is null) { e.CancelCommand(); return; }
            string candidate = Text.Remove(SelectionStart, SelectionLength).Insert(SelectionStart, text);
            string clean = Clean(candidate);
            if (!ReminderCommands.IsAllowedPrefix(clean)) { e.CancelCommand(); Rejected?.Invoke(); }
            else if (candidate != clean) { e.CancelCommand(); Accept(clean, Clean(candidate[..(SelectionStart + text.Length)]).Length); }
        });
        TextChanged += (_, _) =>
        {
            if (restoring) return;
            string clean = Clean(Text);
            if (ReminderCommands.IsAllowedPrefix(clean)) { if (clean != Text) Accept(clean, Math.Min(CaretIndex, clean.Length)); else { accepted = Text; acceptedCaret = CaretIndex; } return; }
            restoring = true; Text = accepted; CaretIndex = Math.Min(acceptedCaret, Text.Length); restoring = false;
            Rejected?.Invoke();
        };
    }
    internal static string Clean(string text)
    {
        var output = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsLetterOrDigit(c) || c == ':') output.Append(c);
            else if (char.IsWhiteSpace(c) || c is '-' or '–' or '—') output.Append(' ');
            else if (c is '.' or ',' && i > 0 && char.IsDigit(text[i - 1]) && (i + 1 == text.Length || char.IsDigit(text[i + 1]))) output.Append(c);
        }
        string clean = output.ToString();
        if (!ReminderCommands.IsAllowedPrefix(clean)) clean = clean.TrimEnd('.', ',');
        return clean;
    }
    private void Accept(string text, int caret)
    {
        accepted = text; acceptedCaret = Math.Clamp(caret, 0, text.Length);
        restoring = true; Text = text; CaretIndex = acceptedCaret; restoring = false;
    }
    private bool Allowed(string insertion) => ReminderCommands.IsAllowedPrefix(Text.Remove(SelectionStart, SelectionLength).Insert(SelectionStart, insertion));
}
