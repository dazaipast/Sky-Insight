using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SkyInsight.Setup;

public partial class SetupWindow : Window {
    const uint Synchronize = 0x00100000;

    readonly SetupRequest request;
    const int BarCount = 56;
    const double BarStep = 3.08 / (BarCount - 1);
    static readonly Color Accent = Color.FromRgb(0x67, 0xE8, 0xC3);
    static readonly Color Dim = Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF);
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(80) };
    readonly Rectangle[] levels = new Rectangle[BarCount];
    readonly bool motion = MotionAllowed();
    DateTime started;
    bool busy;
    bool launchWhenDone;

    public SetupWindow(SetupRequest request) {
        this.request = request;
        InitializeComponent();
        if (request.Preview) Topmost = true;
        Agreement.Text = ReadAgreement();
        NextButton.IsEnabled = false;
        BuildLevels();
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
        if (request.Preview) {
            Accept.IsChecked = true;
            Next_Click(this, new RoutedEventArgs());
            return;
        }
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
        Intro.Visibility = Visibility.Collapsed;
        Terms.Visibility = Visibility.Collapsed;
        Install.Visibility = Visibility.Visible;
        Status.Visibility = Visibility.Visible;
        started = DateTime.UtcNow;
        clock.Start();
        if (request.Preview || string.IsNullOrWhiteSpace(request.SetupPath)) {
            await Task.Delay(request.Preview ? 9000 : 2600);
            clock.Stop();
            Finish(request.Preview ? "Sky Insight установлен" : "Файл установки не передан.", request.Preview);
            return;
        }
        await RunInstall();
    }

    void BuildLevels() {
        for (var i = 0; i < levels.Length; i++) {
            var bar = new Rectangle {
                Height = 28,
                Margin = new Thickness(1.5, 0, 1.5, 0),
                RadiusX = 2,
                RadiusY = 2,
                VerticalAlignment = VerticalAlignment.Bottom,
                Fill = new SolidColorBrush(Dim),
                RenderTransformOrigin = new Point(0.5, 1),
                RenderTransform = new ScaleTransform(1, 0.22)
            };
            levels[i] = bar;
            Levels.Children.Add(bar);
        }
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

    void Tick(object? sender, EventArgs e) => SetLevel(false);

    void SetLevel(bool complete) {
        var elapsed = complete || !motion ? 100.0 : (DateTime.UtcNow - started).TotalSeconds;
        for (var i = 0; i < levels.Length; i++) {
            var bar = levels[i];
            var local = elapsed - i * BarStep;
            var scale = (ScaleTransform)bar.RenderTransform;
            scale.ScaleY = Sample(local);
            var lit = local <= 0.35 ? 0 : local >= 0.84 ? 1 : (local - 0.35) / 0.49;
            ((SolidColorBrush)bar.Fill).Color = Mix(Dim, Accent, lit);
        }
    }

    static double Sample(double local) {
        if (local <= 0.35) return 0.22;
        if (local >= 4.9) return 0.78;
        if (local <= 0.84) return Lerp(0.22, 1, Ease((local - 0.35) / 0.49));
        if (local <= 1.26) return Lerp(1, 0.62, Ease((local - 0.84) / 0.42));
        return Lerp(0.62, 0.78, Ease((local - 1.26) / 3.64));
    }

    static double Ease(double u) => u * u * (3 - 2 * u);

    static double Lerp(double a, double b, double t) => a + (b - a) * t;

    static Color Mix(Color from, Color to, double t) {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * t);
        return Color.FromRgb(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }

    void Finish(string text, bool ok) {
        launchWhenDone = ok;
        busy = false;
        SetLevel(true);
        Status.Text = text;
        NextButton.Content = ok ? "Готово" : "Закрыть";
        NextButton.IsEnabled = true;
        CloseButton.IsEnabled = true;
        CancelButton.Visibility = Visibility.Collapsed;
    }

    void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e) {
        if (busy) e.Cancel = true;
    }

    void LaunchApp() {
        var exe = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Sky Insight", "SkyInsight.exe");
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

    static bool MotionAllowed() {
        var enabled = true;
        return SystemParametersInfo(0x1042, 0, ref enabled, 0) && enabled;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint winIni);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr OpenMutex(uint access, bool inherit, string name);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
}
