using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using GlassIsland.Core;
using GlassIsland.Services;
using static GlassIsland.Core.Native;

namespace GlassIsland;

/// <summary>Open, closed, pop-up, tucked and hidden: what each state looks like and how the island moves between them.</summary>
public partial class MainWindow
{
    // ───────────────────────────── states ─────────────────────────────

    void Expand(string? tab = null)
    {
        _collapseTimer.Stop();
        _trimTimer.Stop();
        if (_expanded)
        {
            if (tab != null) SelectTab(tab);
            return;
        }
        _expanded = true;
        _tuckTimer.Stop();
        LeaveTuck();
        if (_toastActive)
        {
            _toastTimer.Stop();
            _toastActive = false;
            Fade(ToastLayer, 0, 90, 0, () => !_toastActive);
        }
        StopVisualizer();
        RestartCaptureTimer();
        _vm.RefreshAudio();
        _vm.Walls.RefreshState();

        ExpandedLayer.Visibility = Visibility.Visible;
        ExpandedLayer.UpdateLayout();
        SelectTab(tab ?? _tab, animate: false);

        SetSpringFeel(bouncy: true);
        Retarget();
        StartAnimating();

        Fade(CollapsedLayer, 0, 90, 0, () => _expanded);
        if (_instant)
        {
            ExpandedLayer.BeginAnimation(OpacityProperty, null);
            ExpandedLayer.Opacity = 1;
            ExpandScale.ScaleX = ExpandScale.ScaleY = 1;
            return;
        }
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        ExpandedLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(260)) { BeginTime = Ms(70), EasingFunction = ease });
        ExpandScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.9, 1, Ms(460)) { EasingFunction = ease });
        ExpandScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.82, 1, Ms(460)) { EasingFunction = ease });
    }

    void Collapse()
    {
        if (!_expanded) return;
        _expanded = false;
        _collapseTimer.Stop();
        StopScroll();
        ExitKeyboard(restoreFocus: true);
        SetSpringFeel(bouncy: false);
        _hovering = false;
        Retarget();
        StartAnimating();

        Fade(ExpandedLayer, 0, 110, 0, () => !_expanded);
        if (!_instant)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            ExpandScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, Ms(160)) { EasingFunction = ease });
            ExpandScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, Ms(160)) { EasingFunction = ease });
        }
        Fade(CollapsedLayer, 1, 220, 110);
        UpdatePill();
        RestartCaptureTimer();
        _trimTimer.Stop();   // re-arm: trim 30 s after the *last* close
        _trimTimer.Start();
        ScheduleTuck();
    }

    void SelectTab(string tab, bool animate = true)
    {
        string old = _tab;
        _tab = tab;
        if (tab != "Wallpapers") StopScroll();
        TabHome.Tag = tab == "Home";
        TabWalls.Tag = tab == "Wallpapers";
        TabTheme.Tag = tab == "Theme";
        TabFocus.Tag = tab == "Focus";
        TabAsk.Tag = tab == "Ask";

        var panels = new (string Name, FrameworkElement El)[] { ("Home", HomePanel), ("Wallpapers", WallPanel), ("Theme", ThemePanel), ("Focus", FocusPanel), ("Ask", AskPanel) };
        int oldIndex = Array.FindIndex(panels, p => p.Name == old), newIndex = Array.FindIndex(panels, p => p.Name == tab);
        foreach (var (name, el) in panels)
        {
            if (name == tab)
            {
                el.Visibility = Visibility.Visible;
                if (animate && old != tab && !_instant)
                {
                    var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                    el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(240)) { BeginTime = Ms(40), EasingFunction = ease });
                    ((TranslateTransform)el.RenderTransform).BeginAnimation(TranslateTransform.XProperty,
                        new DoubleAnimation(newIndex > oldIndex ? 18 : -18, 0, Ms(380)) { EasingFunction = ease });
                }
                else
                {
                    el.BeginAnimation(OpacityProperty, null);
                    el.Opacity = 1;
                }
            }
            else el.Visibility = Visibility.Collapsed;
        }

        ExpandedLayer.Height = PanelHeight(tab);
        if (tab == "Wallpapers") _ = _vm.Walls.EnsureLoadedAsync();
        if (tab == "Focus" || tab == "Wallpapers") UpdateChips();
        if (tab == "Ask" && !_instant) FocusAskInput();

        MoveIndicator(animate && !_instant);
        Retarget();
        StartAnimating();
    }

    /// <summary>
    /// Builds every panel's visual tree once while nobody is looking (invisible, clipped away), so the first
    /// open of a tab doesn't spend a frame creating ~40 wallpaper tiles and templates.
    /// </summary>
    void WarmUpPanels()
    {
        if (_expanded) return;
        ExpandedLayer.BeginAnimation(OpacityProperty, null);
        ExpandedLayer.Opacity = 0;
        ExpandedLayer.Visibility = Visibility.Visible;
        foreach (var panel in new FrameworkElement[] { HomePanel, WallPanel, ThemePanel, FocusPanel, AskPanel })
        {
            panel.Visibility = Visibility.Visible;
            ExpandedLayer.UpdateLayout();
            panel.Visibility = Visibility.Collapsed;
        }
        ExpandedLayer.Visibility = Visibility.Collapsed;
        SelectTab(_tab, animate: false);
    }

    void MoveIndicator(bool animate)
    {
        var btn = _tab switch { "Wallpapers" => TabWalls, "Theme" => TabTheme, "Focus" => TabFocus, "Ask" => TabAsk, _ => TabHome };
        if (btn.ActualWidth <= 0) TabBar.UpdateLayout();
        var p = btn.TranslatePoint(new Point(0, 0), TabBar);
        _tabX.Target = p.X;
        _tabW.Target = btn.ActualWidth;
        if (!animate) { _tabX.Snap(); _tabW.Snap(); ApplyGeometry(); }
        else StartAnimating();
    }

    void UpdatePill()
    {
        var mode = PillMode();
        void Show(FrameworkElement el, bool on)
        {
            if (on && el.Visibility != Visibility.Visible)
            {
                el.Visibility = Visibility.Visible;
                if (!_instant) el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(260)) { BeginTime = Ms(80) });
            }
            else if (!on) el.Visibility = Visibility.Collapsed;
        }
        Show(PillIdle, mode == "idle");
        Show(PillMusic, mode == "music");
        Show(PillTimer, mode == "timer");

        if (mode == "music" && !_expanded && !_hiddenForFullscreen && !_userAway && !_toastActive && !_tucked) StartVisualizer(); else StopVisualizer();
        UpdatePillLabels();
        UpdateLine();
        if (!_expanded)
        {
            SetSpringFeel(bouncy: true);
            Retarget();
            StartAnimating();
        }
    }

    void UpdatePillLabels()
    {
        Fade(PillTitle, _hovering ? 1 : 0, 180, _hovering ? 90 : 0);
        Fade(PillTimerTitle, _hovering ? 1 : 0, 180, _hovering ? 90 : 0);
    }

    void StartVisualizer()
    {
        if (_visualizerRunning) return;
        _visualizerRunning = true;
        _visualizer.Begin(this, true);
    }

    void StopVisualizer()
    {
        if (!_visualizerRunning) return;
        _visualizerRunning = false;
        _visualizer.Stop(this);
    }

    // ───────────────────────────── live activities ─────────────────────────────

    string _toastKind = "info";

    void ShowToast(string title, string subtitle, ImageSource? image, string glyph, string kind = "info")
    {
        // No pop-ups over a fullscreen video or game.
        if (_expanded || _hiddenForFullscreen || _fsOverlay) return;
        _toastKind = kind;
        ToastTitle.Text = title;
        ToastSub.Text = subtitle;
        if (image != null)
        {
            ToastImageBrush.ImageSource = image;
            ToastImage.Visibility = Visibility.Visible;
            ToastGlyphHost.Visibility = Visibility.Collapsed;
        }
        else
        {
            ToastGlyph.Text = glyph;
            ToastImage.Visibility = Visibility.Collapsed;
            ToastGlyphHost.Visibility = Visibility.Visible;
        }
        _toastActive = true;
        _tuckTimer.Stop();
        // A live activity pops out of the line, then tucks back in afterwards.
        LeaveTuck();
        StopVisualizer();
        SetSpringFeel(bouncy: true);
        Retarget();
        StartAnimating();
        Fade(CollapsedLayer, 0, 80, 0, () => _toastActive || _expanded);
        Fade(ToastLayer, 1, 220, 90);
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    void EndToast()
    {
        if (!_toastActive) return;
        _toastActive = false;
        Fade(ToastLayer, 0, 120, 0, () => !_toastActive);
        if (!_expanded) Fade(CollapsedLayer, 1, 220, 100);
        SetSpringFeel(bouncy: false);
        UpdatePill();
        ScheduleTuck();
    }

    // ───────────────────────────── tucking (get out of the way) ─────────────────────────────

    double _lineFill;

    /// <summary>Restarts the countdown after which an untouched pill tucks into a line.</summary>
    void ScheduleTuck()
    {
        _tuckTimer.Stop();
        // In fullscreen the island gets out of the way fast, whatever the normal tuck setting is.
        double s = _fsOverlay ? 1.2 : _vm.Settings.TuckSeconds;
        if (s <= 0 || _expanded || App.Scripted)
        {
            if (s <= 0 && _tucked) Untuck();
            return;
        }
        _tuckTimer.Interval = TimeSpan.FromSeconds(s);
        _tuckTimer.Start();
    }

    void Tuck()
    {
        if (_tucked || _expanded || _toastActive) return;
        _tucked = true;
        Trace("tucked");
        _hovering = false;
        StopVisualizer();
        RestartCaptureTimer();                // a 5 px line needs no live glass: capture pauses while tucked
        HotZone.Visibility = Visibility.Visible;
        Fade(CollapsedLayer, 0, 110, 0, () => _tucked);
        Fade(ShadowBox, 0, 160);
        Fade(LineLayer, 1, 220, 120);
        Fade(Island, TuckHidden ? 0 : 1, 260, 120);
        UpdateLine();
        SetSpringFeel(bouncy: false);
        Retarget();
        StartAnimating();
    }

    /// <summary>Back to the pill (hover on the top edge, hotkey, live activity…).</summary>
    void Untuck()
    {
        if (!_tucked) return;
        Trace("untucked");
        LeaveTuck();
        UpdatePill();
        ScheduleTuck();
    }

    void LeaveTuck()
    {
        if (!_tucked) return;
        _tucked = false;
        HotZone.Visibility = Visibility.Collapsed;
        Fade(LineLayer, 0, 90, 0, () => !_tucked);
        Fade(Island, 1, 120);
        Fade(ShadowBox, 0.42, 220, 80);
        if (!_toastActive && !_expanded) Fade(CollapsedLayer, 1, 220, 90);
        SetSpringFeel(bouncy: true);
        Retarget();
        StartAnimating();
        CaptureBackdrop();
        RestartCaptureTimer();
    }

    /// <summary>The line doubles as a tiny status: focus progress in accent, or the album color while music plays.</summary>
    void UpdateLine()
    {
        if (_vm.Focus.IsActive)
        {
            LineFill.Fill = (Brush)FindResource("AccentBrush");
            LineFill.Opacity = 1;
            _lineFill = Math.Clamp(_vm.Focus.Progress, 0.04, 1);
        }
        else if (_vm.Media.IsPlaying)
        {
            LineFill.Fill = _vm.Media.ArtBrush;
            LineFill.Opacity = 0.9;
            _lineFill = 1;
        }
        else _lineFill = 0;
        LineFill.Width = LineLayer.Width * _lineFill;
    }

    bool MouseNearIsland()
    {
        if (!GetCursorPos(out var p)) return false;
        double W = _w.Value * _dpi, H = _h.Value * _dpi, pad = 24 * _dpi;
        double left = _screenRect.X + (_screenRect.Width - W) / 2, top = _screenRect.Y + _y.Value * _dpi;
        return p.X >= left - pad && p.X <= left + W + pad && p.Y >= _screenRect.Y && p.Y <= top + H + pad;
    }

    void HotZone_MouseEnter(object sender, MouseEventArgs e) => Untuck();

    void HotZone_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Expand();
    }

    // ───────────────────────────── fullscreen / memory ─────────────────────────────

    void CheckFullscreen()
    {
        // Nobody is looking: stop the music bars (the only continuous animation) until the user is back.
        bool away = IdleSeconds() > 90;
        if (away != _userAway)
        {
            _userAway = away;
            UpdatePill();
        }
        if (App.Scripted) return;
        var kind = _vm.Settings.HideInFullscreen ? GetFullscreen(_monitor) : Fullscreen.None;

        // F11 / video fullscreen: invisible, but the top-centre notch area still reveals it.
        bool overlay = kind == Fullscreen.Overlay;
        if (overlay != _fsOverlay)
        {
            _fsOverlay = overlay;
            App.Log((overlay ? "Fullscreen: hidden until hovered" : "Fullscreen ended") + $" — foreground {ForegroundInfo()}");
            if (overlay) EnterFullscreenTuck(); else LeaveFullscreenTuck();
        }

        // Exclusive fullscreen (games, presentations): nothing can draw on top, so hide outright.
        bool exclusive = kind == Fullscreen.Exclusive;
        if (exclusive == _hiddenForFullscreen || _expanded) return;
        App.Log((exclusive ? "Hidden: exclusive fullscreen or presentation mode" : "Shown: exclusive fullscreen ended") + $" — foreground {ForegroundInfo()}");
        if (exclusive)
        {
            _hiddenForFullscreen = true;
            RestartCaptureTimer();
            StopVisualizer();
            Visibility = Visibility.Hidden;
        }
        else ShowFromFullscreen();
    }

    bool _fsOverlay;


    /// <summary>When tucked, show nothing (fullscreen, or the user's choice) rather than the slim line.</summary>
    bool TuckHidden => _fsOverlay || _vm.Settings.TuckStyle == "Hidden";

    void EnterFullscreenTuck()
    {
        // Stay above the fullscreen window so the hover zone keeps working.
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        if (_expanded) return;                      // closing the panel tucks it
        if (_toastActive) { _toastTimer.Stop(); EndToast(); }
        if (_tucked) Fade(Island, 0, 200);
        else Tuck();
    }

    void LeaveFullscreenTuck()
    {
        if (_tucked) Fade(Island, TuckHidden ? 0 : 1, 220);
        ScheduleTuck();
    }

    void ShowFromFullscreen()
    {
        _hiddenForFullscreen = false;
        Visibility = Visibility.Visible;
        PlaceWindow();
        CaptureBackdrop();
        RestartCaptureTimer();
        UpdatePill();
    }

    void TrimMemory()
    {
        if (_expanded) return;
        ThumbLoader.ReleaseAll();
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        using var p = Process.GetCurrentProcess();
        EmptyWorkingSet(p.Handle);
        Trace($"trim: managed heap {GC.GetTotalMemory(false) / 1048576.0:F1} MB, private {p.PrivateMemorySize64 / 1048576.0:F1} MB");
    }
}
