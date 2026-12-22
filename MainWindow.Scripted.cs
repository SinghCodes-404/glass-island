using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GlassIsland.Core;
using GlassIsland.Services;
using GlassIsland.ViewModels;
using static GlassIsland.Core.Native;

namespace GlassIsland;

/// <summary>Runs started from the command line: screenshots, the demo clip, the assistant test and the benchmark.</summary>
public partial class MainWindow
{
    // ───────────────────────────── design snapshots (--snapshot <dir> [--demo]) ─────────────────────────────

    async Task RunSnapshots(string dir)
    {
        Directory.CreateDirectory(dir);
        _instant = true;
        if (App.BackdropPath != null)
        {
            LoadFakeScreen(App.BackdropPath);
            CaptureBackdrop();
        }
        if (App.Demo) LoadDemoData();
        await Settle();
        await Shot(dir, "01-pill");

        _hovering = true; Retarget(); UpdatePillLabels();
        await Settle();
        await Shot(dir, "02-pill-hover");
        _hovering = false;

        Expand("Home");
        await Settle();
        await Shot(dir, "03-home");

        SelectTab("Wallpapers");
        await _vm.Walls.EnsureLoadedAsync();
        await Task.Delay(1800);
        await Settle();
        await Shot(dir, "04-wallpapers");

        SelectTab("Theme");
        await Settle();
        await Shot(dir, "05-theme");

        SelectTab("Focus");
        await Settle();
        await Shot(dir, "06-focus");

        SelectTab("Ask");
        await Settle();
        await Shot(dir, "06b-ask");
        if (App.Demo)
        {
            _vm.Assistant.LoadDemo();
            await Settle();
            ChatScroll.ScrollToEnd();
            await Settle();
            await Shot(dir, "06c-ask-chat");
        }

        Collapse();
        if (App.Demo) _vm.Focus.Demo(TimeSpan.FromSeconds(17 * 60 + 42));
        await Settle();
        await Shot(dir, "07-pill-timer");

        _vm.Focus.ResetCommand.Execute(null);
        ShowToast("Space Tacos!", "Scene wallpaper applied", null, "");
        await Settle();
        await Shot(dir, "08-toast");

        EndToast();
        Tuck();
        await Settle();
        await Shot(dir, "09-tucked-line");

        Close();
    }

    void LoadDemoData()
    {
        _vm.Media.LoadDemo();
        if (_vm.Focus.Todos.Count == 0)
            foreach (var t in new[] { "Ship the island v1", "Review wallpaper picks", "Reply to design feedback" })
                _vm.Focus.Todos.Add(new TodoItem(t, t.StartsWith("Review"), () => { }));
    }

    // ───────────────────────────── demo clip (--clip <dir> [--backdrop <image>]) ─────────────────────────────

    /// <summary>
    /// Plays a tour of the island with made-up data and saves it as numbered pictures. Screen recorders can't do this:
    /// the island is excluded from capture. "frames.txt" lists the pictures with their real durations, for
    /// ffmpeg -f concat -i frames.txt.
    /// </summary>
    async Task RunClip(string dir)
    {
        Directory.CreateDirectory(dir);
        LoadDemoData();
        await _vm.Walls.EnsureLoadedAsync();
        WarmUpPanels();
        // A still picture of the screen (or the chosen image) stands in for the live desktop.
        if (App.BackdropPath != null) LoadFakeScreen(App.BackdropPath);
        else
        {
            var mon = PrimaryMonitorRect();
            _fakeScreen = BackdropCapture.CaptureRaw(new Int32Rect(mon.Left, mon.Top, mon.Width, mon.Height));
        }
        SnapshotBg.Source = new CroppedBitmap(_fakeScreen, ScreenRegion());
        SnapshotBg.Visibility = Visibility.Visible;
        CaptureBackdrop();
        await Task.Delay(800);

        var times = new List<TimeSpan>();
        var saves = new List<Task>();
        void Record(object? sender, EventArgs e)
        {
            var t = ((RenderingEventArgs)e).RenderingTime;
            if (times.Count > 0 && (t - times[^1]).TotalMilliseconds < 38) return;   // about 25 pictures a second
            times.Add(t);
            var rtb = new RenderTargetBitmap(_screenRect.Width, _screenRect.Height, 96 * _dpi, 96 * _dpi, PixelFormats.Pbgra32);
            rtb.Render(Root);
            rtb.Freeze();
            var path = Path.Combine(dir, $"frame-{times.Count:0000}.png");
            saves.Add(Task.Run(() =>
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using var fs = File.Create(path);
                enc.Save(fs);
            }));
        }

        CompositionTarget.Rendering += Record;
        await Task.Delay(900);
        Island_MouseEnter(Island, null!);
        await Task.Delay(1100);
        Expand("Home");
        await Task.Delay(1800);
        SelectTab("Wallpapers");
        await Task.Delay(1100);
        for (int i = 0; i < 6; i++) { ScrollBy(110); await Task.Delay(140); }
        await Task.Delay(700);
        SelectTab("Theme");
        await Task.Delay(1400);
        _vm.Assistant.LoadDemo();
        SelectTab("Ask");
        await Task.Delay(1900);
        Collapse();
        _vm.Focus.Demo(TimeSpan.FromSeconds(17 * 60 + 42));
        await Task.Delay(1500);
        ShowToast("Focus session complete", "Nice work, take a short break", null, "\uE73E");
        await Task.Delay(1900);
        EndToast();
        Tuck();
        await Task.Delay(1300);
        CompositionTarget.Rendering -= Record;
        await Task.WhenAll(saves);

        var list = new System.Text.StringBuilder("ffconcat version 1.0\n");
        for (int i = 0; i < times.Count; i++)
        {
            double seconds = i + 1 < times.Count ? (times[i + 1] - times[i]).TotalSeconds : 0.04;
            list.Append(System.Globalization.CultureInfo.InvariantCulture, $"file frame-{i + 1:0000}.png\nduration {seconds:F4}\n");
        }
        File.WriteAllText(Path.Combine(dir, "frames.txt"), list.ToString());
        Close();
    }

    // ───────────────────────────── assistant test (--ask "prompt") ─────────────────────────────

    /// <summary>Sends each prompt through the real assistant (stored key) and logs the conversation, never the key.</summary>
    async Task RunAskTest()
    {
        AppSettings.ReadOnly = true;
        GeminiAgent.Debug = true;
        await _vm.Media.InitAsync();
        var a = _vm.Assistant;
        if (!a.HasKey) { App.Log("ASK: no API key stored; add it in the Ask tab first."); Close(); return; }
        foreach (var prompt in App.AskPrompts)
        {
            a.Send(prompt);
            var start = DateTime.Now;
            await Task.Delay(200);
            while (a.IsBusy && DateTime.Now - start < TimeSpan.FromSeconds(90)) await Task.Delay(150);
            var reply = a.Messages.LastOrDefault();
            App.Log($"ASK> {prompt}\n      reply ({(DateTime.Now - start).TotalSeconds:F1}s{(reply?.IsError == true ? ", ERROR" : "")}): {reply?.Text}\n      actions: {string.Join(" | ", reply?.Actions ?? [])}");
        }
        Close();
    }

    // ───────────────────────────── benchmark (--bench <file>) ─────────────────────────────

    FrameStats? _bench;

    async Task RunBench(string file)
    {
        await _vm.Walls.EnsureLoadedAsync();
        WarmUpPanels();             // same as a real startup
        await Task.Delay(500);
        var s = _bench = new FrameStats();
        s.Attach();
        async Task Phase(string name, int ms, Action? act = null)
        {
            s.Begin(name);
            act?.Invoke();
            await Task.Delay(ms);
            s.End();
        }

        await Phase("pill-idle", 1500);
        await Phase("hover-in", 800, () => Island_MouseEnter(Island, null!));
        await Phase("hover-out", 800, () => Island_MouseLeave(Island, null!));
        await Phase("expand", 1200, () => Expand("Home"));
        await Phase("tab-walls", 1500, () => SelectTab("Wallpapers"));
        s.Begin("scroll");
        for (int i = 0; i < 24; i++) { ScrollBy(i < 12 ? 140 : -140); await Task.Delay(125); }
        await Task.Delay(300);
        s.End();
        using var prof = new AllocProfiler { Recording = true };
        await Phase("tab-theme", 800, () => SelectTab("Theme"));
        await Phase("tab-focus", 800, () => SelectTab("Focus"));
        await Phase("tab-home", 800, () => SelectTab("Home"));
        await Phase("open-idle", 2000);
        await Phase("collapse", 1200, Collapse);
        await Phase("tuck", 1000, Tuck);
        await Phase("untuck", 1000, Untuck);
        s.Detach();
        prof.Recording = false;
        // Real-world cost without the benchmark's forced redraws: the pill at rest (music bars if music plays).
        await Task.Delay(1500);
        await Phase("pill-real", 5000);
        File.WriteAllText(file + ".alloc.txt", "Top allocating types after the scroll phase:\n" + prof.Top(15));

        using (var p = Process.GetCurrentProcess())
            File.WriteAllText(file, s + $"working set {p.WorkingSet64 / 1048576.0:F1} MB, private {p.PrivateMemorySize64 / 1048576.0:F1} MB, managed heap {GC.GetTotalMemory(false) / 1048576.0:F1} MB, gen2 GCs {GC.CollectionCount(2)}\n");
        Close();
    }

    async Task Settle()
    {
        Trace($"settle: tab={_tab} expanded={_expanded} animating={_animating}");
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        SnapAll();
        await Task.Delay(150);
        SnapAll();
    }

    async Task Shot(string dir, string name)
    {
        CaptureBackdropSync();
        ComposeGlass();
        SnapshotBg.Source = _fakeScreen != null ? new CroppedBitmap(_fakeScreen, ScreenRegion()) : BackdropCapture.CaptureRaw(_screenRect);
        SnapshotBg.Visibility = Visibility.Visible;
        UpdateLayout();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        var rtb = new RenderTargetBitmap(_screenRect.Width, _screenRect.Height, 96 * _dpi, 96 * _dpi, PixelFormats.Pbgra32);
        rtb.Render(Root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(Path.Combine(dir, name + ".png"))) enc.Save(fs);
        SnapshotBg.Visibility = Visibility.Collapsed;
    }
}
