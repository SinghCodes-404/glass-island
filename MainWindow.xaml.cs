using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GlassIsland.Core;
using GlassIsland.Services;
using GlassIsland.ViewModels;
using static GlassIsland.Core.Native;

namespace GlassIsland;

public partial class MainWindow : Window
{
    const double TopMargin = 8, TuckedTop = 3;
    const double ExpandedWinW = 760, ExpandedWinH = 456;
    const double ExpandedW = 680;

    readonly MainViewModel _vm = new();
    readonly BackdropCapture _capture = new();
    readonly DispatcherTimer _collapseTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(2600) };
    readonly DispatcherTimer _fullscreenTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
    readonly DispatcherTimer _trimTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
    readonly DispatcherTimer _tuckTimer = new(DispatcherPriority.Background);

    // Geometry is driven by springs; frames are only rendered while one of them is moving.
    readonly Spring _w = new(176, epsilon: 0.15), _h = new(34, epsilon: 0.15), _r = new(17, epsilon: 0.15);
    readonly Spring _tabX = new(0, 420, 34, 0.15), _tabW = new(80, 420, 34, 0.15);
    readonly Spring _tint = new(0.42, 70, 17, 0.002);
    readonly Spring _y = new(TopMargin, 320, 31, 0.05);   // distance from the top edge (smaller when tucked)

    IntPtr _hwnd;
    double _dpi = 1, _winW = ExpandedWinW, _winH = ExpandedWinH;
    Int32Rect _screenRect;
    RECT _monitor;               // the monitor the island is on
    bool _expanded, _hovering, _toastActive, _animating, _keyboardMode, _hiddenForFullscreen, _instant;
    bool _visualizerRunning, _scrolling, _userAway, _tucked;
    string _tab = "Home";
    IntPtr _prevForeground;
    TimeSpan _lastFrame;
    int _traceFrames;
    readonly Storyboard _visualizer;
    ScrollViewer? _wallScroll;
    double _scrollTarget;
    readonly List<Button> _monitorChips = [], _presetChips = [];

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        _visualizer = (Storyboard)Resources["Visualizer"];
        foreach (var p in new FrameworkElement[] { HomePanel, WallPanel, ThemePanel, FocusPanel, AskPanel }) p.RenderTransform = new TranslateTransform();

        _collapseTimer.Tick += (_, _) =>
        {
            _collapseTimer.Stop();
            if (_expanded && !_keyboardMode && !Island.IsMouseOver && Mouse.LeftButton == MouseButtonState.Released) Collapse();
        };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); EndToast(); };
        _fullscreenTimer.Tick += (_, _) => CheckFullscreen();
        _fullscreenTimer.Interval = TimeSpan.FromSeconds(1);
        _trimTimer.Tick += (_, _) => { _trimTimer.Stop(); TrimMemory(); };
        _tuckTimer.Tick += (_, _) =>
        {
            _tuckTimer.Stop();
            // Trust the real cursor position: a "mouse left" event isn't always delivered (e.g. the cursor jumps).
            bool near = MouseNearIsland();
            if (!near && _hovering) { _hovering = false; UpdatePillLabels(); }
            if (_expanded || _toastActive || near) ScheduleTuck();
            else Tuck();
        };
        _vm.Theme.IslandBehaviorChanged += () =>
        {
            if (!_vm.Settings.HideInFullscreen && _hiddenForFullscreen) ShowFromFullscreen();
            if (_tucked) { Retarget(); StartAnimating(); UpdateLine(); }
            ScheduleTuck();
        };

        _vm.Toast += (title, sub, image, glyph) => ShowToast(title, sub, image, glyph, image != null ? "wallpaper" : "info");
        _vm.Media.PlaybackChanged += UpdatePill;
        _vm.Media.TrackChanged += () =>
        {
            if (!_expanded && _vm.Media.IsPlaying) ShowToast(_vm.Media.Title, _vm.Media.Artist, _vm.Media.Art, "", "music");
        };
        _vm.Focus.RunningChanged += UpdatePill;
        _vm.Focus.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FocusViewModel.IsActive)) UpdatePill();
            if (e.PropertyName == nameof(FocusViewModel.Minutes)) UpdateChips();
            if (e.PropertyName == nameof(FocusViewModel.Progress) && _tucked) UpdateLine();
        };
        _vm.Focus.Finished += () => ShowToast("Focus session complete", "Nice work, take a short break", null, "");
        _vm.Focus.Todos.CollectionChanged += (_, _) => UpdateTodoEmpty();
        _vm.Theme.GlassModeChanged += ApplyGlassMode;
        _vm.Theme.IslandDisplayChanged += MoveToChosenDisplay;
        _vm.Walls.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(WallpapersViewModel.Rows) or nameof(WallpapersViewModel.IsLoading)) UpdateWallEmpty();
            if (e.PropertyName == nameof(WallpapersViewModel.Monitor)) UpdateChips();
        };
        UpdateTodoEmpty();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closed += OnClosed;
        Deactivated += (_, _) =>
        {
            if (!_keyboardMode) return;
            ExitKeyboard(restoreFocus: false);
            if (_expanded && !Island.IsMouseOver) Collapse();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && _expanded) { Collapse(); e.Handled = true; } };
        SearchBox.PreviewMouseLeftButtonDown += (_, _) => EnterKeyboard();
        TodoBox.PreviewMouseLeftButtonDown += (_, _) => EnterKeyboard();
        AskBox.PreviewMouseLeftButtonDown += (_, _) => EnterKeyboard();
        KeyBox.PreviewMouseLeftButtonDown += (_, _) => EnterKeyboard();
        _vm.Assistant.Messages.CollectionChanged += (_, e) =>
        {
            AskEmpty.Visibility = _vm.Assistant.Messages.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (e.NewItems != null)
                foreach (ChatMessage m in e.NewItems)
                    m.PropertyChanged += (_, pe) => { if (pe.PropertyName == nameof(ChatMessage.Text)) ScrollChatToEnd(); };
            ScrollChatToEnd();
        };
        WallList.PreviewMouseWheel += SmoothWheel;
    }

    // ───────────────────────────── window plumbing ─────────────────────────────

    void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int ex = GetWindowLong(_hwnd, GWL_EXSTYLE);
        SetWindowLong(_hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

        // Per-pixel transparency through DWM instead of WPF's layered-window mode. Layered windows force a
        // GPU→CPU read-back of every frame; this path stays on the GPU, which is what makes animation smooth.
        var src = HwndSource.FromHwnd(_hwnd)!;
        src.CompositionTarget.BackgroundColor = Colors.Transparent;
        src.AddHook(WndProc);
        SetWindowLong(_hwnd, GWL_STYLE, WS_POPUP | WS_CLIPSIBLINGS | WS_CLIPCHILDREN | (GetWindowLong(_hwnd, GWL_STYLE) & WS_VISIBLE));
        var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(_hwnd, ref margins);
        int noRound = DWMWCP_DONOTROUND, noBorder = DWMWA_COLOR_NONE;
        DwmSetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref noRound, sizeof(int));
        DwmSetWindowAttribute(_hwnd, DWMWA_BORDER_COLOR, ref noBorder, sizeof(int));
        SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        StartCaptureWorker();
        if (!App.Scripted) RegisterFirstFreeHotkey();
        ApplyGlassMode();
        PlaceWindow();
    }

    /// <summary>Tries a few global shortcuts and keeps the first one no other app owns.</summary>
    void RegisterFirstFreeHotkey()
    {
        (uint Mods, uint Key, string Label)[] candidates =
        [
            (MOD_CONTROL | MOD_ALT, VK_SPACE, "Ctrl + Alt + Space"),
            (MOD_ALT, VK_OEM_3, "Alt + `"),
            (MOD_CONTROL | MOD_ALT, VK_I, "Ctrl + Alt + I"),
            (MOD_CONTROL | MOD_SHIFT, VK_SPACE, "Ctrl + Shift + Space"),
        ];
        foreach (var (mods, key, label) in candidates)
        {
            if (!RegisterHotKey(_hwnd, 1, mods | MOD_NOREPEAT, key)) continue;
            _vm.Hotkey = label;
            App.Log("Hotkey: " + label);
            return;
        }
        _vm.Hotkey = "No free shortcut";
        App.Log("All hotkey candidates are taken by other apps.");
    }

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_HOTKEY:
                handled = true;
                Trace($"hotkey expanded={_expanded}");
                if (_expanded) Collapse();
                else
                {
                    if (_hiddenForFullscreen) ShowFromFullscreen();
                    Expand();
                }
                break;
            case WM_MOUSEACTIVATE when !_keyboardMode:
                handled = true;
                return new IntPtr(MA_NOACTIVATE);
            case WM_DISPLAYCHANGE:
            case WM_DPICHANGED:
                Dispatcher.BeginInvoke(() => { PlaceWindow(); _vm.Theme.RefreshDisplays(); }, DispatcherPriority.Background);
                break;
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Centers the window at the top of its monitor. It keeps its full size forever (resizing a GPU
    /// surface is slow); what is visible and clickable is controlled by the window region instead.
    /// </summary>
    void PlaceWindow()
    {
        if (_hwnd == IntPtr.Zero) return;
        _winW = ExpandedWinW;
        _winH = ExpandedWinH;
        (_monitor, uint dpi) = IslandMonitor(_vm.Settings.IslandDisplay);
        _dpi = dpi / 96.0;
        int w = (int)Math.Round(_winW * _dpi), h = (int)Math.Round(_winH * _dpi);
        int x = _monitor.Left + (_monitor.Width - w) / 2, y = _monitor.Top;
        _screenRect = new Int32Rect(x, y, w, h);
        SetWindowPos(_hwnd, HWND_TOPMOST, x, y, w, h, SWP_NOACTIVATE);
        Root.Width = _winW;
        Root.Height = _winH;
        _regionRect = Rect.Empty;
        ApplyGeometry();
        UpdateRegion(settled: true);
        UpdateCaptureArea();
    }

    /// <summary>Another monitor was picked in the Theme tab. The panel closes, since the mouse stays behind.</summary>
    void MoveToChosenDisplay()
    {
        Collapse();
        PlaceWindow();
        UpdateRegion(settled: false);   // the closing panel is still larger than the pill
        CaptureBackdrop();
    }

    // ── window region: only the island (plus room for its shadow) is visible and catches the mouse ──

    Rect _regionRect = Rect.Empty;

    Rect IslandBounds(double w, double h, double y) => new((_winW - w) / 2, y, w, h);

    /// <summary>
    /// While animating, the region only grows (to cover both the current and the target shape, so a frame is
    /// never clipped); once settled it shrinks to fit. That is two region updates per transition, not one per frame.
    /// </summary>
    void UpdateRegion(bool settled)
    {
        if (_hwnd == IntPtr.Zero) return;
        var r = IslandBounds(_w.Target, _h.Target, _y.Target);
        if (!settled) r.Union(IslandBounds(_w.Value, _h.Value, _y.Value));
        if (_tucked) r.Union(new Rect((_winW - HotZone.Width) / 2, 0, HotZone.Width, HotZone.Height));
        // room for the soft shadow and spring overshoot
        r = new Rect(Math.Max(0, r.X - 18), 0, Math.Min(_winW, r.Width + 36), Math.Min(_winH, r.Bottom + 26));
        if (!settled && !_regionRect.IsEmpty) r.Union(_regionRect);
        if (r == _regionRect) return;
        _regionRect = r;
        var rgn = CreateRectRgn((int)Math.Floor(r.X * _dpi), (int)Math.Floor(r.Y * _dpi), (int)Math.Ceiling(r.Right * _dpi), (int)Math.Ceiling(r.Bottom * _dpi));
        SetWindowRgn(_hwnd, rgn, true); // the system owns rgn from here on
    }

    async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyGeometry();
        UpdatePill();
        CaptureBackdrop();
        RestartCaptureTimer();
        _fullscreenTimer.Start();

        if (App.SnapshotDir != null)
        {
            AppSettings.ReadOnly = true;
            if (!App.Demo) await _vm.Media.InitAsync();
            await RunSnapshots(App.SnapshotDir);
            return;
        }
        if (App.ClipDir != null)
        {
            AppSettings.ReadOnly = true;
            await RunClip(App.ClipDir);
            return;
        }
        if (App.AskPrompts.Count > 0)
        {
            await RunAskTest();
            return;
        }
        if (App.BenchFile != null)
        {
            AppSettings.ReadOnly = true;
            var target = (HwndTarget)PresentationSource.FromVisual(this)!.CompositionTarget;
            App.Log($"render tier={RenderCapability.Tier >> 16} renderMode={target.RenderMode} processMode={RenderOptions.ProcessRenderMode}");
            await _vm.Media.InitAsync();
            await RunBench(App.BenchFile);
            return;
        }
        await _vm.Media.InitAsync();
        if (App.JustInstalled != null)
            ShowToast($"Glass Island {App.JustInstalled}", "It starts automatically when you sign in", null, "");
        ScheduleTuck();
        // Index wallpapers quietly in the background so the first open of the tab is instant.
        await Task.Delay(TimeSpan.FromSeconds(6));
        await _vm.Walls.EnsureLoadedAsync();
        WarmUpPanels();
        // Startup work is done: hand the one-off memory (JSON parsing, JIT, decode buffers) back to Windows.
        if (!_expanded) TrimMemory();
    }

    void OnClosed(object? sender, EventArgs e)
    {
        Trace("closed");
        _closing = true;
        _captureKick.Set();
        UnregisterHotKey(_hwnd, 1);
        _vm.Settings.SaveNow();
        _capture.Dispose();
    }

    // ───────────────────────────── helpers ─────────────────────────────

    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    /// <summary>Opacity fade; optionally collapses the element afterwards if <paramref name="collapseIf"/> still holds.</summary>
    void Fade(UIElement el, double to, int ms, int delay = 0, Func<bool>? collapseIf = null)
    {
        if (to > 0) el.Visibility = Visibility.Visible;
        if (_instant)
        {
            el.BeginAnimation(OpacityProperty, null);
            el.Opacity = to;
            if (to <= 0 && collapseIf?.Invoke() == true) el.Visibility = Visibility.Collapsed;
            return;
        }
        var a = new DoubleAnimation(to, Ms(ms)) { BeginTime = Ms(delay), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        if (collapseIf != null && to <= 0)
            a.Completed += (_, _) => { if (collapseIf()) el.Visibility = Visibility.Collapsed; };
        el.BeginAnimation(OpacityProperty, a);
    }
}
