using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.Core;
using static GlassIsland.Core.Native;

namespace GlassIsland;

/// <summary>Mouse, keyboard, scrolling and the text boxes.</summary>
public partial class MainWindow
{
    // ───────────────────────────── input ─────────────────────────────

    void Island_MouseEnter(object sender, MouseEventArgs e)
    {
        _collapseTimer.Stop();
        _tuckTimer.Stop();
        if (_tucked) { Untuck(); return; }
        if (_expanded || _toastActive) return;
        _hovering = true;
        SetSpringFeel(bouncy: true);
        Retarget();
        StartAnimating();
        UpdatePillLabels();
    }

    void Island_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_expanded)
        {
            if (!_keyboardMode) _collapseTimer.Start();
            return;
        }
        _hovering = false;
        Retarget();
        StartAnimating();
        UpdatePillLabels();
        ScheduleTuck();
    }

    void Island_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_expanded) return;
        e.Handled = true;
        if (_toastActive && _toastKind == "music")
        {
            _toastTimer.Stop();
            EndToast();
            _vm.Media.OpenPlayer();
            return;
        }
        Expand(_toastActive && _toastKind == "wallpaper" ? "Wallpapers" : null);
    }

    /// <summary>Album art (card, pill or song toast): bring the player that is playing to the front.</summary>
    void OpenPlayer_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_vm.Media.OpenPlayer()) Collapse();
    }

    /// <summary>Like the iPhone's island: tapping the album art opens the app, tapping elsewhere expands.</summary>
    void PillArt_Click(object sender, MouseButtonEventArgs e)
    {
        if (_expanded || _tucked) return;
        e.Handled = true;
        _vm.Media.OpenPlayer();
    }

    void Tab_Click(object sender, RoutedEventArgs e)
    {
        var tab = sender == TabWalls ? "Wallpapers" : sender == TabTheme ? "Theme" : sender == TabFocus ? "Focus" : sender == TabAsk ? "Ask" : "Home";
        if (tab != _tab) SelectTab(tab);
    }

    void Collapse_Click(object sender, RoutedEventArgs e) => Collapse();

    void Quit_Click(object sender, RoutedEventArgs e) => Close();

    // ───────────────────────────── Ask (Gemini) ─────────────────────────────

    void FocusAskInput()
    {
        EnterKeyboard();
        Dispatcher.BeginInvoke(() => { if (_vm.Assistant.HasKey) AskBox.Focus(); else KeyBox.Focus(); }, DispatcherPriority.Input);
    }

    void AskBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _vm.Assistant.SendCommand.Execute(null);
        e.Handled = true;
    }

    bool _scrollQueued;

    /// <summary>Keeps the newest message in view while a reply streams in (at most once per frame).</summary>
    void ScrollChatToEnd()
    {
        if (_scrollQueued) return;
        _scrollQueued = true;
        Dispatcher.BeginInvoke(() => { _scrollQueued = false; ChatScroll.ScrollToEnd(); }, DispatcherPriority.Background);
    }

    async void SaveKey_Click(object sender, RoutedEventArgs e) => await SaveKeyAsync();

    void KeyBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        _ = SaveKeyAsync();
    }

    void KeyBox_PasswordChanged(object sender, RoutedEventArgs e) =>
        KeyPlaceholder.Visibility = KeyBox.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    async Task SaveKeyAsync()
    {
        await _vm.Assistant.SaveKeyAsync(KeyBox.Password);
        if (!_vm.Assistant.HasKey) return;
        KeyBox.Clear();          // don't keep the key in the UI
        AskBox.Focus();
    }

    void TodoBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _vm.Focus.AddTodoCommand.Execute(null);
        e.Handled = true;
    }

    void EnterKeyboard()
    {
        if (_keyboardMode) return;
        _prevForeground = GetForegroundWindow();
        _keyboardMode = true;
        SetWindowLong(_hwnd, GWL_EXSTYLE, GetWindowLong(_hwnd, GWL_EXSTYLE) & ~WS_EX_NOACTIVATE);
        Activate();
    }

    void ExitKeyboard(bool restoreFocus)
    {
        if (!_keyboardMode) return;
        _keyboardMode = false;
        SetWindowLong(_hwnd, GWL_EXSTYLE, GetWindowLong(_hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE);
        Keyboard.ClearFocus();
        if (restoreFocus && _prevForeground != IntPtr.Zero && IsWindow(_prevForeground) && GetForegroundWindow() == _hwnd)
            SetForegroundWindow(_prevForeground);
    }

    void SmoothWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = ScrollBy(-e.Delta * 0.85);
    }

    bool ScrollBy(double delta)
    {
        _wallScroll ??= WallList.Template?.FindName("WallScroll", WallList) as ScrollViewer;
        if (_wallScroll == null) return false;
        if (!_scrolling) _scrollTarget = _wallScroll.VerticalOffset;
        _scrollTarget = Math.Clamp(_scrollTarget + delta, 0, _wallScroll.ScrollableHeight);
        if (_scrolling) return true;
        _scrolling = true;
        CompositionTarget.Rendering += ScrollFrame;
        return true;
    }

    TimeSpan _lastScrollFrame;
    double _lastScrollOffset = double.NaN;
    int _stuckFrames;

    void ScrollFrame(object? sender, EventArgs e)
    {
        var t = ((RenderingEventArgs)e).RenderingTime;
        if (t == _lastScrollFrame) return;
        double dt = _lastScrollFrame == default ? 1 / 60.0 : Math.Min((t - _lastScrollFrame).TotalSeconds, 1 / 20.0);
        _lastScrollFrame = t;

        var sv = _wallScroll!;
        double cur = sv.VerticalOffset;
        // Stop when hidden, when the list can no longer move (e.g. the tab changed mid-glide), or on arrival.
        // Without this guard the loop could run forever and keep the whole app rendering every frame.
        _stuckFrames = !double.IsNaN(_lastScrollOffset) && Math.Abs(cur - _lastScrollOffset) < 0.01 ? _stuckFrames + 1 : 0;
        bool stuck = _stuckFrames >= 2;
        if (!sv.IsVisible || stuck || Math.Abs(_scrollTarget - cur) < 0.5)
        {
            if (sv.IsVisible && !stuck) sv.ScrollToVerticalOffset(_scrollTarget);
            StopScroll();
            return;
        }
        _lastScrollOffset = cur;
        // frame-rate independent glide (same feel at 60 Hz and 144 Hz)
        sv.ScrollToVerticalOffset(cur + (_scrollTarget - cur) * (1 - Math.Exp(-dt * 16)));
    }

    void StopScroll()
    {
        if (!_scrolling) return;
        CompositionTarget.Rendering -= ScrollFrame;
        _scrolling = false;
        _lastScrollFrame = default;
        _lastScrollOffset = double.NaN;
        _stuckFrames = 0;
    }

    void MonitorChip_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && !_monitorChips.Contains(b)) _monitorChips.Add(b);
        UpdateChips();
    }

    void PresetChip_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && !_presetChips.Contains(b)) _presetChips.Add(b);
        UpdateChips();
    }

    void UpdateChips()
    {
        foreach (var b in _monitorChips)
            b.Tag = (b.CommandParameter as string == "All" ? 0 : int.TryParse(b.CommandParameter as string, out var i) ? i : -1) == _vm.Walls.Monitor;
        foreach (var b in _presetChips)
            b.Tag = b.CommandParameter is int m && m == _vm.Focus.Minutes;
    }

    void UpdateWallEmpty() =>
        WallEmpty.Visibility = _vm.Walls.Rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    void UpdateTodoEmpty() =>
        TodoEmpty.Visibility = _vm.Focus.Todos.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
}
