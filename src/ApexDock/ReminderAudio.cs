using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ApexDock;

internal static class ReminderAudio
{
    private sealed class Playback : IDisposable
    {
        public readonly System.Windows.Media.MediaPlayer Player = new();
        public readonly HashSet<string> Ids = new();
        public readonly HashSet<string> LoopIds = new();
        public readonly string Kind;
        public bool Disposed;
        public Playback(string kind, string selection, double volume, IEnumerable<Reminder> reminders)
        {
            Kind = kind;
            foreach (var reminder in reminders) { Ids.Add(reminder.Id); if (reminder.Kind == "timer" && reminder.RepeatSound) LoopIds.Add(reminder.Id); }
            Player.Volume = Math.Clamp(volume / 100, 0, 1);
            Player.MediaEnded += (_, _) => { if (!Disposed && LoopIds.Count > 0) { Player.Position = TimeSpan.Zero; Player.Play(); } };
            Player.MediaFailed += (_, e) => Log.Write("Reminder audio: " + e.ErrorException.Message);
            Player.Open(new Uri(Resolve(selection))); Player.Play(); Active.Add(this);
        }
        public void Dispose() { if (Disposed) return; Disposed = true; Player.Stop(); Player.Close(); Active.Remove(this); }
    }
    public sealed class Session : IDisposable
    {
        private readonly List<Playback> players = new();
        internal Session(IEnumerable<Reminder> reminders, Settings settings)
        {
            foreach (var group in reminders.GroupBy(r => r.Kind))
            {
                string selection = group.Key == "alarm" ? settings.AlarmSound : settings.TimerSound;
                if (selection == "none") continue;
                try { players.Add(new Playback(group.Key, selection, group.Key == "alarm" ? settings.AlarmVolume : settings.TimerVolume, group)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) { Log.Write("Reminder audio: " + e.Message); }
            }
        }
        public void Acknowledge(string id)
        {
            foreach (var playback in players) { playback.Ids.Remove(id); playback.LoopIds.Remove(id); if (playback.Ids.Count == 0) playback.Dispose(); }
        }
        public void Dispose() { foreach (var player in players) player.Dispose(); }
    }
    private static readonly List<Playback> Active = new();
    private static Playback? preview;
    public static Session PlayNotifications(IEnumerable<Reminder> reminders, Settings settings) => new(reminders, settings);
    public static void StopPreview() { preview?.Dispose(); preview = null; }
    public static void Stop() { foreach (var playback in Active.ToArray()) playback.Dispose(); preview = null; }
    public static void UpdateVolume(string kind, double volume) { foreach (var playback in Active.Where(p => p.Kind == kind)) playback.Player.Volume = Math.Clamp(volume / 100, 0, 1); }
    public static void Preview(string selection, double volume = 70, string kind = "timer")
    {
        StopPreview(); if (selection == "none") return;
        try { preview = new Playback(kind, selection, volume, Array.Empty<Reminder>()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) { Log.Write("Audio preview: " + e.Message); }
    }
    private static string Resolve(string selection)
    {
        if (selection.StartsWith("file:", StringComparison.Ordinal)) return selection[5..];
        if (selection == "system")
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"AppEvents\Schemes\Apps\.Default\SystemExclamation\.Current");
            if (key?.GetValue("") is string systemPath && File.Exists(Environment.ExpandEnvironmentVariables(systemPath))) return Environment.ExpandEnvironmentVariables(systemPath);
        }
        string directory = Path.Combine(Log.DirectoryPath, "Sounds"); Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, selection == "bell" ? "builtin-bell.wav" : "builtin-chime.wav");
        if (!File.Exists(path)) File.WriteAllBytes(path, CreateWave(selection)); return path;
    }
    public static byte[] CreateWave(string selection)
    {
        double[] notes = selection == "bell" ? new[] { 660d, 880d, 660d, 880d } : new[] { 880d, 1174.66, 1567.98 };
        const int rate = 22050, noteSamples = 6615;
        int samples = notes.Length * noteSamples;
        using var output = new MemoryStream(); using var writer = new BinaryWriter(output, Encoding.ASCII, true);
        writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + samples * 2); writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16); writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(samples * 2);
        foreach (double note in notes) for (int i = 0; i < noteSamples; i++)
        {
            double t = i / (double)rate;
            double envelope = Math.Min(1, i / 220.0) * Math.Exp(-12 * t) * Math.Min(1, (noteSamples - i) / 220.0);
            writer.Write((short)(Math.Sin(2 * Math.PI * note * t) * envelope * short.MaxValue * .28));
        }
        return output.ToArray();
    }
    public static string ImportWave(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length is < 44 or > 20_000_000) throw new InvalidOperationException(L.T("Выберите WAV-файл размером до 20 МБ.", "Select a WAV file up to 20 MB."));
        byte[] bytes = File.ReadAllBytes(path);
        if (Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE") throw new InvalidOperationException(L.T("Нужен звук в формате WAV.", "A WAV audio file is required."));
        using (var stream = new MemoryStream(bytes)) using (var player = new SoundPlayer(stream)) player.Load();
        string directory = Path.Combine(Log.DirectoryPath, "Sounds"); Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, Convert.ToHexString(SHA256.HashData(bytes))[..24] + ".wav");
        File.WriteAllBytes(target, bytes); return "file:" + target;
    }
}
