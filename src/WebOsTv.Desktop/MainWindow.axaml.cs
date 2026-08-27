using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace WebOsTv.Desktop;

public partial class MainWindow : Window
{
    private Process? _serverProcess;
    private int _port = 8080;
    private CancellationTokenSource? _readyCts;

    public MainWindow()
    {
        InitializeComponent();
        QuitBtn.Click += OnQuit;
        OpenBtn.Click += OnOpenBrowser;
        OpenBtn.IsEnabled = false;
        Opened += async (_, _) => await StartServerAsync();
    }

    private async Task StartServerAsync()
    {
        try
        {
            // Trouve l'exécutable WebOsTv.Web à côté du Desktop
            var baseDir = AppContext.BaseDirectory;
            var webExe = FindServerExe(baseDir);

            if (webExe == null)
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    StatusDot.Fill = Avalonia.Media.Brush.Parse("#ef4444");
                    StatusLabel.Text = "Impossible de trouver le serveur RePulse.";
                });
                return;
            }

            var psi = new ProcessStartInfo
            {
                FileName = webExe,
                Arguments = "--no-browser",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            _serverProcess = Process.Start(psi)!;

            // Attend que le serveur réponde (max 10s)
            _readyCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var ready = await WaitForServerReady(_readyCts.Token);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (ready)
                {
                    UrlLabel.Text = $"http://localhost:{_port}";
                    StatusLabel.Text = "Serveur en cours d'exécution";
                    StatusDot.Fill = Avalonia.Media.Brush.Parse("#22c55e");
                    OpenBtn.IsEnabled = true;
                }
                else
                {
                    StatusDot.Fill = Avalonia.Media.Brush.Parse("#f59e0b");
                    StatusLabel.Text = "Démarrage en cours…";
                    UrlLabel.Text = $"http://localhost:{_port}";
                    OpenBtn.IsEnabled = true;
                }
            });
        }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                StatusDot.Fill = Avalonia.Media.Brush.Parse("#ef4444");
                StatusLabel.Text = $"Erreur : {ex.Message}";
            });
        }
    }

    private static string? FindServerExe(string baseDir)
    {
        // En développement : ../WebOsTv.Web/bin/Debug/net10.0/WebOsTv.Web
        // En distribution : même dossier
        var candidates = new[]
        {
            Path.Combine(baseDir, "WebOsTv.Web"),
            Path.Combine(baseDir, "WebOsTv.Web.exe"),
            Path.Combine(baseDir, "..", "WebOsTv.Web", "WebOsTv.Web"),
            Path.Combine(baseDir, "..", "WebOsTv.Web", "WebOsTv.Web.exe"),
            // Chemin relatif dev : depuis bin/Debug/net10.0/
            Path.Combine(baseDir, "..", "..", "..", "..", "WebOsTv.Web", "bin", "Debug", "net10.0", "WebOsTv.Web"),
        };

        foreach (var c in candidates)
        {
            var normalized = Path.GetFullPath(c);
            if (File.Exists(normalized)) return normalized;
            if (File.Exists(normalized + ".exe")) return normalized + ".exe";
        }
        return null;
    }

    private async Task<bool> WaitForServerReady(CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(1) };
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var resp = await http.GetAsync($"http://localhost:{_port}/", ct);
                if (resp.IsSuccessStatusCode) return true;
            }
            catch { }
            await Task.Delay(500, ct).ContinueWith(_ => { }); // ignore cancel
        }
        return false;
    }

    private void OnOpenBrowser(object? sender, RoutedEventArgs e)
    {
        var url = $"http://localhost:{_port}";
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                Process.Start("xdg-open", url);
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                Process.Start("open", url);
        }
        catch { /* ignore */ }
    }

    private async void OnQuit(object? sender, RoutedEventArgs e)
    {
        QuitBtn.IsEnabled = false;
        OpenBtn.IsEnabled = false;
        StatusLabel.Text = "Arrêt en cours…";
        StatusDot.Fill = Avalonia.Media.Brush.Parse("#f59e0b");

        try { _serverProcess?.Kill(entireProcessTree: true); } catch { }
        await Task.Delay(300);
        Close();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        _readyCts?.Cancel();
        try { _serverProcess?.Kill(entireProcessTree: true); } catch { }
    }
}