using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static GlassIsland.Core.Native;

namespace GlassIsland;

/// <summary>The liquid glass: reading the screen on a background thread and refracting it behind the island.</summary>
public partial class MainWindow
{
    // ───────────────────────────── glass backdrop ─────────────────────────────

    void ApplyGlassMode()
    {
        bool liquid = _vm.Settings.LiquidGlass;
        // GI_SHOWINCAPTURE=1 (debug): let real screenshots see the window, to verify on-screen composition.
        bool exclude = liquid && Environment.GetEnvironmentVariable("GI_SHOWINCAPTURE") != "1";
        if (_hwnd != IntPtr.Zero && !SetWindowDisplayAffinity(_hwnd, exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE))
            App.Log("SetWindowDisplayAffinity failed");
        BackdropHost.Visibility = liquid ? Visibility.Visible : Visibility.Collapsed;
        if (liquid) CaptureBackdrop();
        else
        {
            _capture.Release();
            BackdropImg.Source = null;
            _tint.Target = 0.9;
        }
        RestartCaptureTimer();
        StartAnimating();
    }

    // ── background capture worker: screen reads never block the UI thread ──

    readonly AutoResetEvent _captureKick = new(false);
    readonly object _captureCfgLock = new();
    Int32Rect _capRect;
    Rect _capLuma;
    volatile bool _captureEnabled, _closing;
    volatile int _captureIntervalMs = 1000;

    void StartCaptureWorker()
    {
        new Thread(CaptureLoop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "glass-capture" }.Start();
    }

    void CaptureLoop()
    {
        while (!_closing)
        {
            _captureKick.WaitOne(_captureEnabled ? _captureIntervalMs : Timeout.Infinite);
            if (_closing) return;
            if (!_captureEnabled || _fakeScreen != null) continue;
            Int32Rect rect; Rect luma;
            lock (_captureCfgLock) { rect = _capRect; luma = _capLuma; }
            if (rect.Width == 0) continue;
            long t0 = Stopwatch.GetTimestamp();
            bool changed;
            try { changed = _capture.Grab(rect, luma); }
            catch (Exception ex) { App.Log("capture failed: " + ex.Message); continue; }
            _bench?.AddCapture(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
            if (changed) Dispatcher.BeginInvoke(OnBackdropReady, DispatcherPriority.Render);
        }
    }

    /// <summary>
    /// Glass refresh rate: ~5 fps while the panel is open, 1 fps as a pill, off when tucked/hidden/solid.
    /// Blurred glass barely changes frame to frame, so a low rate is invisible but saves a lot.
    /// </summary>
    void RestartCaptureTimer()
    {
        bool on = _vm.Settings.LiquidGlass && !_hiddenForFullscreen && !_tucked;
        _captureIntervalMs = _expanded ? 200 : 1000;
        _captureEnabled = on;
        UpdateCaptureArea();
        if (on) _captureKick.Set();
    }

    /// <summary>Asks the worker for a fresh frame right away (e.g. after a state change).</summary>
    void CaptureBackdrop()
    {
        if (!_vm.Settings.LiquidGlass || _screenRect.Width == 0) return;
        if (_fakeScreen != null)
        {
            UpdateCaptureArea();
            if (_capture.GrabFrom(_fakeScreen, ScreenRegion(), _capLuma)) OnBackdropReady();
            return;
        }
        UpdateCaptureArea();
        _captureKick.Set();
    }

    /// <summary>Synchronous capture, for design snapshots only.</summary>
    void CaptureBackdropSync()
    {
        UpdateCaptureArea();
        bool changed = _fakeScreen != null ? _capture.GrabFrom(_fakeScreen, ScreenRegion(), _capLuma) : _capture.Grab(_screenRect, _capLuma);
        if (changed) OnBackdropReady();
    }

    void UpdateCaptureArea()
    {
        double W = _w.Target, H = _h.Target;
        lock (_captureCfgLock)
        {
            _capRect = _screenRect;
            _capLuma = _winW > 0 ? new Rect((_winW - W) / 2 / _winW, _y.Target / _winH, W / _winW, H / _winH) : Rect.Empty;
        }
    }

    void OnBackdropReady()
    {
        if (!_vm.Settings.LiquidGlass) return;
        ComposeGlass();
        // Brighter backgrounds get a denser tint so white text always reads.
        double target = 0.16 + 0.44 * _capture.Luminance;
        if (Math.Abs(_tint.Target - target) > 0.015)
        {
            _tint.Target = target;
            StartAnimating();
        }
    }

    /// <summary>Refracts the rim of the glass for the island's current shape (cheap; runs per frame while morphing).</summary>
    void ComposeGlass()
    {
        if (!_vm.Settings.LiquidGlass) return;
        double W = Math.Max(8, _w.Value), H = Math.Max(3, _h.Value), R = Math.Clamp(_r.Value, 0, H / 2);
        _capture.Compose(new Rect((_winW - W) / 2, _y.Value, W, H), R, new Size(_winW, _winH));
        if (!ReferenceEquals(BackdropImg.Source, _capture.Bitmap)) BackdropImg.Source = _capture.Bitmap;
    }

    // Design snapshots can render over a chosen image instead of the live screen (--backdrop <image>).
    BitmapSource? _fakeScreen;

    Int32Rect ScreenRegion()
    {
        var mon = PrimaryMonitorRect();
        return new Int32Rect(_screenRect.X - mon.Left, _screenRect.Y - mon.Top, _screenRect.Width, _screenRect.Height);
    }

    void LoadFakeScreen(string path)
    {
        var mon = PrimaryMonitorRect();
        var img = new BitmapImage();
        img.BeginInit();
        img.UriSource = new Uri(Path.GetFullPath(path));
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.EndInit();
        // cover-fit the image to the monitor, like a wallpaper
        double scale = Math.Max((double)mon.Width / img.PixelWidth, (double)mon.Height / img.PixelHeight);
        var scaled = new TransformedBitmap(img, new ScaleTransform(scale, scale));
        int ox = (scaled.PixelWidth - mon.Width) / 2, oy = (scaled.PixelHeight - mon.Height) / 2;
        var cropped = new CroppedBitmap(scaled, new Int32Rect(ox, oy, mon.Width, mon.Height));
        var final = new WriteableBitmap(new FormatConvertedBitmap(cropped, PixelFormats.Bgr32, null, 0));
        final.Freeze();
        _fakeScreen = final;
    }
}
