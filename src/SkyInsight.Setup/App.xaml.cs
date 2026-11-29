using System;
using System.Threading;
using System.Windows;

namespace SkyInsight.Setup;

public partial class App : Application {
    Mutex? gate;

    protected override void OnStartup(StartupEventArgs e) {
        gate = new Mutex(true, @"Local\SkyInsight.SetupUi", out var created);
        if (!created) {
            Shutdown();
            return;
        }
        var window = new SetupWindow(SetupRequest.Parse(e.Args));
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e) {
        gate?.Dispose();
        base.OnExit(e);
    }
}

public sealed record SetupRequest(string? SetupPath, int ParentId, bool Preview, bool Uninstall) {
    public static SetupRequest Parse(string[] args) {
        string? setup = null;
        var parent = 0;
        var preview = false;
        var uninstall = false;
        foreach (var arg in args) {
            if (arg.StartsWith("/setup=", StringComparison.OrdinalIgnoreCase)) setup = arg[7..].Trim('"');
            else if (arg.StartsWith("/parent=", StringComparison.OrdinalIgnoreCase)) int.TryParse(arg[8..], out parent);
            else if (string.Equals(arg, "/preview", StringComparison.OrdinalIgnoreCase)) preview = true;
            else if (string.Equals(arg, "/uninstall", StringComparison.OrdinalIgnoreCase)) uninstall = true;
        }
        return new SetupRequest(setup, parent, preview, uninstall);
    }
}
