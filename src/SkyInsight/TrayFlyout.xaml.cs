using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SkyInsight;

public partial class TrayFlyout : Window
{
    private readonly Action open;
    private readonly Func<Task> exit;
    private readonly Func<int> active;
    private readonly DispatcherTimer dismiss = new() { Interval = TimeSpan.FromSeconds(9) };
    private bool exiting;
    private bool armed;
    private bool sticky;
    private DateTime shownAt;

    public TrayFlyout(Action open, Func<Task> exit, Func<int> active)
    {
        this.open = open;
        this.exit = exit;
        this.active = active;
        InitializeComponent();
        Mark.Source = AppMark();
        dismiss.Tick += (_, _) => { dismiss.Stop(); Hide(); };
        Activated += (_, _) => armed = true;
        Deactivated += (_, _) => { if (sticky || exiting || !armed || (DateTime.UtcNow - shownAt).TotalMilliseconds < 500) return; armed = false; Hide(); };
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { Hide(); args.Handled = true; } };
        MouseEnter += (_, _) => dismiss.Stop();
        MouseLeave += (_, _) => { if (Explain.IsVisible) dismiss.Start(); };
        OpenButton.Click += (_, _) => { Hide(); open(); };
        ExitButton.Click += async (_, _) => {
            if (exiting) return;
            exiting = true;
            OpenButton.IsEnabled = false;
            ExitButton.IsEnabled = false;
            try { await exit(); }
            finally { exiting = false; OpenButton.IsEnabled = true; ExitButton.IsEnabled = true; }
        };
    }

    public void Present(System.Drawing.Point pixel, bool explain)
    {
        dismiss.Stop();
        Explain.Visibility = explain ? Visibility.Visible : Visibility.Collapsed;
        Status.Margin = new Thickness(0, explain ? 8 : 12, 0, 16);
        Refresh();
        Opacity = 0;
        armed = false;
        sticky = explain;
        shownAt = DateTime.UtcNow;
        ShowActivated = !explain;
        Show();
        UpdateLayout();
        MoveTo(pixel);
        Activate();
        if (!explain) OpenButton.Focus();
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        if (explain) dismiss.Start();
    }

    public void Refresh()
    {
        int count; try { count = active(); } catch { Status.Text = "Состояние очереди недоступно."; return; }
        Status.Text = count == 0 ? "Очередь пуста." : "В работе " + count + " " + Word(count) + ".";
    }

    static string Word(int count)
    {
        var tail = count % 100;
        var last = count % 10;
        if (tail is >= 11 and <= 14) return "записей";
        if (last == 1) return "запись";
        if (last is >= 2 and <= 4) return "записи";
        return "записей";
    }

    void MoveTo(System.Drawing.Point pixel)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var screen = System.Windows.Forms.Screen.FromPoint(pixel);
        var area = screen.WorkingArea;
        var x = pixel.X / dpi.DpiScaleX - ActualWidth + 28;
        var y = pixel.Y / dpi.DpiScaleY - ActualHeight - 8;
        var left = area.Left / dpi.DpiScaleX + 8;
        var top = area.Top / dpi.DpiScaleY + 8;
        var right = area.Right / dpi.DpiScaleX - 8;
        var bottom = area.Bottom / dpi.DpiScaleY - 8;
        if (x < left) x = left;
        if (y < top) y = top;
        if (x + ActualWidth > right) x = right - ActualWidth;
        if (y + ActualHeight > bottom) y = bottom - ActualHeight;
        Left = x;
        Top = y;
    }

    static ImageSource AppMark()
    {
        var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/SkyInsight.ico"));
        using var stream = info!.Stream;
        var frames = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames;
        return frames.OrderByDescending(frame => frame.PixelWidth).First();
    }
}
