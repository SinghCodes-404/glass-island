using System.Windows.Threading;

namespace GlassIsland.Core;

/// <summary>The part of the settings that needs the running app: debounced saving on the UI thread.</summary>
public sealed partial class AppSettings
{
    static DispatcherTimer? _saveTimer;

    /// <summary>Set during design snapshots so demo data never touches the user's settings.</summary>
    public static bool ReadOnly { get; set; }

    /// <summary>Debounced save, so rapid toggles cost a single disk write.</summary>
    public void Save()
    {
        if (_saveTimer == null)
        {
            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveNow(); };
        }
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SaveNow()
    {
        if (ReadOnly) return;
        try { SaveTo(FilePath); }
        catch (Exception ex) { App.Log("Settings could not be saved: " + ex.Message); }
    }
}
