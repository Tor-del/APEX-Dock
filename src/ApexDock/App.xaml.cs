using System;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;

namespace ApexDock;

public partial class App : Application
{
    private Mutex? instance;
    private bool ownsInstance;
    private bool restart;
    private bool reset;
    internal void Restart() { restart = true; Shutdown(); }
    internal void ResetAndRestart() { reset = true; Restart(); }
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string instanceName = "Local\\ApexDock.Prototype";
        // An explicitly isolated data profile must not collide with the user's running dock.
        if (Environment.GetEnvironmentVariable("APEX_DOCK_DATA_DIR") is string profile && Path.IsPathFullyQualified(profile))
            instanceName = "Local\\ApexDock.Isolated." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(profile).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant())))[..24];
        instance = new Mutex(true, instanceName, out bool first);
        ownsInstance = first;
        if (!first) { Shutdown(); return; }
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Write(args.Exception.ToString());
            MessageBox.Show(args.Exception.Message, L.T("APEX Dock — ошибка"));
            args.Handled = true;
            Shutdown(1);
        };
        L.Initialize();
        MainWindow = new MainWindow(e.Args);
        MainWindow.Show();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        if (reset) { try { ProfileReset.DeleteData(Log.DirectoryPath); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { MessageBox.Show(error.Message, L.T("Не удалось сбросить настройки", "Unable to reset settings")); } }
        if (ownsInstance) instance?.ReleaseMutex();
        instance?.Dispose(); base.OnExit(e);
        if (restart && Environment.ProcessPath is string executable)
        {
            try { Process.Start(new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory }); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { Log.Write("Restart: " + error.Message); }
        }
    }
}

internal static class Log
{
    public static readonly string DirectoryPath = Environment.GetEnvironmentVariable("APEX_DOCK_DATA_DIR") is string path && Path.IsPathFullyQualified(path) ? path : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ApexDock");
    public static void Write(string message)
    {
        try { Directory.CreateDirectory(DirectoryPath); File.AppendAllText(Path.Combine(DirectoryPath, "prototype.log"), $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
