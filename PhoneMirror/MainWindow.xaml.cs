using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PhoneMirror;

public partial class MainWindow : Window
{
    private CancellationTokenSource? cancellation;
    private Task? session;
    private bool closing;
    private readonly WriteableBitmap bitmap = new(MirrorSession.Width, MirrorSession.Height,
        96, 96, PixelFormats.Bgr32, null);

    public MainWindow()
    {
        InitializeComponent();
        Video.Source = bitmap;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 30);
        Loaded += StartFromArguments;
    }

    private async void StartFromArguments(object sender, RoutedEventArgs e)
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        bool allowSleep = args.Length == 3 && args[2] == "--allow-sleep";
        if ((args.Length == 2 || allowSleep) && args[0] == "--endpoint")
        {
            KeepScreenOn.IsChecked = !allowSleep;
            Address.Text = args[1];
            await TogglePhoneAsync();
        }
        else if (args.Length == 1 && args[0] == "--preview")
            await StartSessionAsync(null);
    }

    private async void ConnectClick(object sender, RoutedEventArgs e) => await TogglePhoneAsync();
    private async void PreviewClick(object sender, RoutedEventArgs e) => await StartSessionAsync(null);
    private async void AddressKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && session is null)
        {
            e.Handled = true;
            await TogglePhoneAsync();
        }
    }

    private async Task TogglePhoneAsync()
    {
        if (cancellation is not null)
        {
            Status.Text = "Stopping…";
            Connect.IsEnabled = false;
            cancellation.Cancel();
            return;
        }

        string? endpoint = MirrorSession.ParseEndpoint(Address.Text);
        if (endpoint is null)
        {
            Status.Text = "Enter a valid IP address and connection port.";
            Address.Focus();
            return;
        }

        await StartSessionAsync(endpoint);
    }

    private async Task StartSessionAsync(string? endpoint)
    {
        if (session is not null || closing)
            return;
        using var stop = new CancellationTokenSource();
        cancellation = stop;
        Connect.Content = "Stop";
        Preview.IsEnabled = false;
        Address.IsEnabled = false;
        KeepScreenOn.IsEnabled = false;
        bool keepScreenOn = KeepScreenOn.IsChecked == true;
        bool preview = endpoint is null;
        Status.Text = preview ? "Starting sample video…" : "Connecting to the phone…";

        int framePending = 0;
        void Render(byte[] buffer)
        {
            // Keep at most one frame queued so the UI cannot build up a video backlog.
            if (Interlocked.Exchange(ref framePending, 1) != 0)
                return;

            byte[] pixels = (byte[])buffer.Clone();
            Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
            {
                Interlocked.Exchange(ref framePending, 0);
                if (cancellation != stop || stop.IsCancellationRequested)
                    return;
                if (Video.Visibility != Visibility.Visible)
                {
                    Idle.Visibility = Visibility.Collapsed;
                    Video.Visibility = Visibility.Visible;
                    Status.Text = preview ? "Sample video · No phone connected" : "Live · View only";
                }
                bitmap.WritePixels(new Int32Rect(0, 0, MirrorSession.Width, MirrorSession.Height),
                    pixels, MirrorSession.Stride, 0);
            }));
        }

        void Report(string text) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (cancellation == stop && !stop.IsCancellationRequested && Video.Visibility != Visibility.Visible)
                Status.Text = text;
        }));

        session = Task.Run(() => endpoint is null ? MirrorSession.RunPreviewAsync(Render, stop.Token)
            : MirrorSession.RunPhoneAsync(endpoint, keepScreenOn, Report, Render, stop.Token));
        try { await session; }
        catch (Exception) when (stop.IsCancellationRequested) { Status.Text = "Ready · View only"; }
        catch (Exception error) when (error is IOException or InvalidOperationException or Win32Exception)
        {
            Status.Text = error.Message;
        }
        finally
        {
            session = null;
            cancellation = null;
            Connect.Content = "Connect";
            Connect.IsEnabled = true;
            Preview.IsEnabled = true;
            Address.IsEnabled = true;
            KeepScreenOn.IsEnabled = true;
            Video.Visibility = Visibility.Collapsed;
            Idle.Visibility = Visibility.Visible;
            if (closing)
                Close();
        }
    }

    private void DragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void PinClick(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        Pin.Content = Topmost ? "Pinned" : "Pin";
    }

    private void CloseClick(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (session is not null)
        {
            e.Cancel = true;
            closing = true;
            cancellation?.Cancel();
        }
        base.OnClosing(e);
    }
}
