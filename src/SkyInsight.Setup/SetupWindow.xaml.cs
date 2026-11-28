using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace SkyInsight.Setup;

public partial class SetupWindow : Window {
    const uint Synchronize = 0x00100000;

    readonly SetupRequest request;
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(80) };
    DateTime started;
    bool busy;
    bool launchWhenDone;
    double track;

    public SetupWindow(SetupRequest request) {
        this.request = request;
        InitializeComponent();
        Agreement.Text = ReadAgreement();
        NextButton.IsEnabled = false;
        clock.Tick += Tick;
        Loaded += (_, _) => PlayIntro();
        Closing += OnClosing;
    }

    static string ReadAgreement() {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("agreement.txt");
        if (stream == null) return "";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    }

    void PlayIntro() {
        AnimateBar(IntroBar1, 0);
        AnimateBar(IntroBar2, 0.08);
        AnimateBar(IntroBar3, 0.16);
        AnimateBar(IntroBar4, 0.24);
        IntroRing.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, new DoubleAnimation(9.8, 0, TimeSpan.FromSeconds(0.55)) { BeginTime = TimeSpan.FromSeconds(0.42), EasingFunction = new QuadraticEase() });
        Fade(IntroTitle, 0.55);
        Fade(IntroVersion, 0.7);
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2100) };
        wait.Tick += (_, _) => { wait.Stop(); ShowTerms(); };
        wait.Start();
    }

    static void AnimateBar(System.Windows.Shapes.Rectangle bar, double delay) {
        var scale = (ScaleTransform)bar.RenderTransform;
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.08, 1, TimeSpan.FromSeconds(0.72)) { BeginTime = TimeSpan.FromSeconds(delay), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
    }

    static void Fade(UIElement element, double delay) {
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.6)) { BeginTime = TimeSpan.FromSeconds(delay) });
    }

    void ShowTerms() {
        Intro.Visibility = Visibility.Collapsed;
        Terms.Visibility = Visibility.Visible;
        NextButton.IsEnabled = Accept.IsChecked == true;
    }

    void Choice_Changed(object sender, RoutedEventArgs e) {
        if (!IsLoaded || busy || launchWhenDone) return;
        NextButton.IsEnabled = Accept.IsChecked == true;
    }

    void Caption_Drag(object sender, System.Windows.Input.MouseButtonEventArgs e) {
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove();
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    async void Next_Click(object sender, RoutedEventArgs e) {
        if (launchWhenDone) {
            if (!request.Preview) LaunchApp();
            Close();
            return;
        }
        if (NextButton.Content as string == "Закрыть") {
            Close();
            return;
        }
        if (Accept.IsChecked != true || busy) return;
        if (AppAlreadyRunning()) {
            MessageBox.Show("Sky Insight сейчас работает.\n\nЗакройте его через «Выход» в трее и повторите установку.", "Sky Insight", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        busy = true;
        NextButton.IsEnabled = false;
        NextButton.Content = "Идёт установка";
        CancelButton.IsEnabled = false;
        CloseButton.IsEnabled = false;
        Terms.Visibility = Visibility.Collapsed;
        Install.Visibility = Visibility.Visible;
        Pulse();
        started = DateTime.UtcNow;
        UpdateLayout();
        track = ((FrameworkElement)Progress.Parent).ActualWidth;
        if (track < 1) track = 360;
        clock.Start();
        if (request.Preview || string.IsNullOrWhiteSpace(request.SetupPath)) {
            await Task.Delay(2600);
            clock.Stop();
            Finish(request.Preview ? "Sky Insight установлен" : "Файл установки не передан.", request.Preview);
            return;
        }
        await RunInstall();
    }

    void Pulse() {
        PulseBar(RunBar1, 0);
        PulseBar(RunBar2, 0.15);
        PulseBar(RunBar3, 0.28);
        PulseBar(RunBar4, 0.08);
    }

    static void PulseBar(System.Windows.Shapes.Rectangle bar, double delay) {
        var scale = (ScaleTransform)bar.RenderTransform;
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.45, 1, TimeSpan.FromSeconds(0.55)) {
            BeginTime = TimeSpan.FromSeconds(delay),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });
    }

    async Task RunInstall() {
        int code;
        try {
            code = await Task.Run(() => {
                if (request.ParentId > 0) {
                    try { Process.GetProcessById(request.ParentId).WaitForExit(15000); }
                    catch (ArgumentException) { }
                }
                var start = new ProcessStartInfo(request.SetupPath!, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SKIPUI=1") {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var process = Process.Start(start) ?? throw new InvalidOperationException("Процесс установки не запустился.");
                process.WaitForExit();
                return process.ExitCode;
            });
        } catch (Exception ex) {
            clock.Stop();
            Finish("Не удалось начать установку. " + ex.Message, false);
            return;
        }
        clock.Stop();
        if (code == 0) Finish("Sky Insight установлен", true);
        else Finish("Установка не завершилась (код " + code + ").", false);
    }

    void Tick(object? sender, EventArgs e) {
        var t = (DateTime.UtcNow - started).TotalSeconds;
        var portion = 1 - Math.Exp(-t / 45.0);
        Progress.Width = track * (0.06 + 0.86 * portion);
    }

    void Finish(string text, bool ok) {
        launchWhenDone = ok;
        busy = false;
        Progress.Width = track;
        Status.Text = text;
        StopPulse();
        NextButton.Content = ok ? "Готово" : "Закрыть";
        NextButton.IsEnabled = true;
        CloseButton.IsEnabled = true;
        CancelButton.Visibility = Visibility.Collapsed;
    }

    void StopPulse() {
        foreach (var bar in new[] { RunBar1, RunBar2, RunBar3, RunBar4 })
            ((ScaleTransform)bar.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }

    void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e) {
        if (busy) e.Cancel = true;
    }

    void LaunchApp() {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Sky Insight", "SkyInsight.exe");
        if (!File.Exists(exe)) return;
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        start.Environment.Remove("DOTNET_ROOT");
        start.Environment.Remove("DOTNET_MULTILEVEL_LOOKUP");
        Process.Start(start);
    }

    static bool AppAlreadyRunning() {
        var handle = OpenMutex(Synchronize, false, @"Local\SkyInsight.Running");
        if (handle == IntPtr.Zero) return false;
        CloseHandle(handle);
        return true;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr OpenMutex(uint access, bool inherit, string name);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
}
