using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GlassIsland.Core;
using static GlassIsland.Core.Native;

namespace GlassIsland;

/// <summary>The island's size and position: springs, the frame loop and the layout they drive.</summary>
public partial class MainWindow
{
    // ───────────────────────────── geometry & springs ─────────────────────────────

    double PanelHeight(string tab) => tab switch { "Wallpapers" => 396, "Ask" => 396, "Theme" => 356, "Focus" => 270, _ => 212 };

    string PillMode() => _vm.Focus.IsActive ? "timer" : _vm.Media.IsPlaying ? "music" : "idle";

    void Retarget()
    {
        double w, h;
        _y.Target = _tucked && !_expanded && !_toastActive ? TuckedTop : TopMargin;
        if (_expanded) { w = ExpandedW; h = PanelHeight(_tab); _r.Target = 32; }
        else if (_toastActive) { w = 340; h = 48; _r.Target = 24; }
        else if (_tucked) { w = 72; h = 5; _r.Target = 2.5; }
        else
        {
            (w, h) = (PillMode(), _hovering) switch
            {
                ("music", false) => (204.0, 34.0),
                ("music", true) => (300.0, 40.0),
                ("timer", false) => (176.0, 34.0),
                ("timer", true) => (232.0, 40.0),
                (_, false) => (176.0, 34.0),
                (_, true) => (196.0, 40.0),
            };
            _r.Target = h / 2;
        }
        _w.Target = w;
        _h.Target = h;
    }

    void SetSpringFeel(bool bouncy)
    {
        foreach (var s in new[] { _w, _h, _r })
        {
            s.Stiffness = bouncy ? 230 : 320;
            s.Damping = bouncy ? 21 : 31;
        }
    }

    void StartAnimating()
    {
        UpdateRegion(settled: false);
        if (_animating) return;
        _animating = true;
        _lastFrame = default;
        CompositionTarget.Rendering += OnFrame;
    }

    void OnFrame(object? sender, EventArgs e)
    {
        var t = ((RenderingEventArgs)e).RenderingTime;
        if (t == _lastFrame) return;
        double dt = _lastFrame == default ? 1 / 60.0 : Math.Min((t - _lastFrame).TotalSeconds, 1 / 24.0);
        _lastFrame = t;
        bool moving = _w.Step(dt) | _h.Step(dt) | _r.Step(dt) | _tabX.Step(dt) | _tabW.Step(dt) | _tint.Step(dt) | _y.Step(dt);
        if (Tracing && ++_traceFrames % 120 == 0)
            App.Log($"frame w={_w.Value:F2}/{_w.Target} h={_h.Value:F2}/{_h.Target} r={_r.Value:F2}/{_r.Target} tx={_tabX.Value:F2}/{_tabX.Target} tw={_tabW.Value:F2}/{_tabW.Target} tint={_tint.Value:F4}/{_tint.Target:F4}");
        ApplyGeometry();
        if (moving) return;
        CompositionTarget.Rendering -= OnFrame;
        _animating = false;
        OnSettled();
    }

    /// <summary>Diagnostics: set GI_TRACE=1 to log state transitions to %APPDATA%\GlassIsland\log.txt.</summary>
    static readonly bool Tracing = Environment.GetEnvironmentVariable("GI_TRACE") == "1";

    static void Trace(string msg)
    {
        if (Tracing) App.Log(msg);
    }

    void OnSettled()
    {
        Trace($"settled expanded={_expanded} w={_w.Value} h={_h.Value}");
        UpdateRegion(settled: true);
        UpdateCaptureArea();
    }

    void SnapAll()
    {
        foreach (var s in new[] { _w, _h, _r, _tabX, _tabW, _tint, _y }) s.Snap();
        ApplyGeometry();
        OnSettled();
    }

    void ApplyGeometry()
    {
        double W = Math.Max(8, _w.Value), H = Math.Max(3, _h.Value), R = Math.Clamp(_r.Value, 0, H / 2), Y = _y.Value;
        Island.Width = W;
        Island.Height = H;
        Island.Margin = new Thickness(0, Y, 0, 0);
        ShadowBox.Margin = new Thickness(0, Y + 7, 0, 0);
        IslandClip.Rect = new Rect(0, 0, W, H);
        IslandClip.RadiusX = IslandClip.RadiusY = R;
        var cr = new CornerRadius(R);
        Tint.CornerRadius = Sheen.CornerRadius = InnerGlow.CornerRadius = Rim.CornerRadius = Shadow1.CornerRadius = cr;
        Shadow2.CornerRadius = new CornerRadius(R + 5);
        Shadow3.CornerRadius = new CornerRadius(R + 10);
        ShadowBox.Width = Math.Max(10, W - 18);
        ShadowBox.Height = Math.Max(4, H - 4);

        // The backdrop image lives in window coordinates so the glass stays registered with the screen behind it.
        double left = (_winW - W) / 2;
        Canvas.SetLeft(BackdropImg, -left);
        Canvas.SetTop(BackdropImg, -Y);
        BackdropImg.Width = _winW;
        BackdropImg.Height = _winH;
        LensScale.CenterX = _winW / 2;
        LensScale.CenterY = Y + H / 2;

        CollapsedLayer.Width = W; CollapsedLayer.Height = H;
        ToastLayer.Width = W; ToastLayer.Height = H;
        LineLayer.Width = W; LineLayer.Height = H;
        LineFill.Width = W * _lineFill;
        Canvas.SetLeft(ExpandedLayer, (W - ExpandedW) / 2);

        Tint.Opacity = _tint.Value;
        TabIndicatorX.X = _tabX.Value;
        TabIndicator.Width = Math.Max(10, _tabW.Value);
        ComposeGlass();
    }
}
