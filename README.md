# Glass Island

A Dynamic Island for Windows, drawn as liquid glass. A small pill at the top of the screen shows the time, the
current song or a focus timer, and opens into a panel for music, wallpapers, themes, tasks and an AI assistant.

![A tour of the island: the pill, the open panel and its tabs, a focus timer, a pop-up and the tucked line](docs/demo.gif)

*Recorded with the app's own `--clip` option, with made-up data over a drawn background.*

Written in C# with WPF on .NET 10, using Windows APIs directly and no third-party packages.

## Features

| | |
|---|---|
| **Pill** | Time and date, album art with live bars, or the focus timer. Short pop-ups for new songs, wallpapers and finished sessions |
| **Home** | Playback controls for any app that uses Windows media controls (Spotify, browsers and others), a week strip, the next task, volume and quick toggles |
| **Wallpapers** | The whole [Wallpaper Engine](https://www.wallpaperengine.io) library with search, favourites, recent and shuffle. Without Wallpaper Engine it shows normal pictures |
| **Theme** | Light, dark or automatic mode, accent colour (or matched to the wallpaper), wallpaper rotation |
| **Focus** | A Pomodoro timer and a task list |
| **Ask** | A Gemini assistant that can operate the island: "dark mode, a rainy wallpaper and 50 minutes of focus". Optional, with your own API key |

After four seconds the pill tucks into a thin line at the top edge, and it hides in fullscreen video and games.
With several monitors, it can sit on any one of them.

| Wallpapers | Focus |
|---|---|
| ![Wallpaper library](docs/wallpapers.png) | ![Focus timer and tasks](docs/focus.png) |
| **Theme** | **Ask** |
| ![Theme and island settings](docs/theme.png) | ![A chat with the assistant](docs/ask.png) |

## Install

Requires Windows 10 (2004) or later on a 64-bit Intel or AMD PC. There is no ready-made download yet, so it is built
from source with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). In PowerShell, in this folder:

```
powershell -ExecutionPolicy Bypass -File install.ps1 -Install
```

This builds `dist\GlassIsland.exe` and installs it. The file can also be copied to another PC and opened there:

| Command | Builds | On the other PC |
|---|---|---|
| `install.ps1` | `GlassIsland.exe`, about 25 MB | Needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) |
| `install.ps1 -Standalone` | Also `GlassIsland-standalone.exe`, about 65 MB | Needs nothing else |

It installs for your account only, without admin rights, adds a Start menu entry and starts when you sign in.
The program is not code-signed, so SmartScreen may warn about it; **More info → Run anyway** continues. To update,
open a newer `GlassIsland.exe`. To remove it, use **Settings → Apps**.

## Using it

| Action | How |
|---|---|
| Open or close | Click the pill, or press the shortcut shown in the Theme tab. The app takes the first free one of Ctrl+Alt+Space, Alt+\`, Ctrl+Alt+I and Ctrl+Shift+Space |
| Peek | Hover over the pill |
| Bring it back when tucked | Move the cursor to the top centre of the screen |
| Open the music player | Click the album art |
| Close the panel | Move the mouse away, or press Esc |
| Change how it tucks, hides or starts | Theme tab, *Island* card |
| Move it to another monitor | Theme tab → Island → *Show on* (shown when more than one is connected) |
| Quit | Theme tab → Quit |

In exclusive-fullscreen games nothing can draw on top, so the island stays hidden until they close.

## Privacy

Settings, tasks and a small log stay on your PC in `%APPDATA%\GlassIsland`. Two features use the internet:

- **HD album art.** Some players give Windows only a tiny cover (Firefox: 60×60). The island then sends the song title
  and artist to Apple's iTunes Search API to find a 600×600 one. Turn it off in Theme → Island → *HD album art (iTunes)*.
- **Ask.** Only when you add a Gemini API key. Your messages go to Google, together with what the assistant looks up to
  answer them, such as the current song or your tasks. The key is stored encrypted with Windows DPAPI.

## How the liquid glass works

1. The island's window is excluded from screen capture (`WDA_EXCLUDEFROMCAPTURE`), so it can read the screen behind
   itself without seeing itself.
2. A background thread copies that region at a quarter of the resolution, blurs it and raises the saturation. Reading
   the screen takes 6 to 15 ms, too long for the thread that draws the animation.
3. Near the edge of the shape, the glass samples the background from further out, and red bends slightly more than blue.
   This bending is what makes it look like a thick piece of glass and not a plain blur. It is recalculated for each
   frame while the island changes shape.
4. The tint gets denser over bright backgrounds so that white text stays readable.

Movement uses damped springs, calculated in small fixed time steps so that it feels the same at 60 Hz and 144 Hz.

## Performance

Measured with version 1.1.0 on one laptop (16 logical cores, 144 Hz display, Release build). CPU is a percentage of one core.

| State | CPU | Memory (working set) |
|---|---|---|
| Tucked into the line | 0 % | about 30 to 70 MB |
| Pill with music bars moving | about 1.2 % | same |
| Panel open and idle | about 1.6 % | about 80 to 90 MB |

| During interaction (`--bench`) | Before optimisation | After |
|---|---|---|
| Opening the panel, slowest frame | 55 ms | 21 ms |
| Opening the Wallpapers tab, slowest frame | 111 ms | 21 ms |
| Scrolling 942 wallpapers, dropped frames | 9 | 0 |
| Full garbage collections in a session | 23 | 2 |

The changes that mattered most:

- **No layered window.** WPF's `AllowsTransparency` copies every frame from the GPU back to the CPU. The window uses DWM
  transparency instead, and a window region lets clicks pass through everywhere except the island.
- **Screen capture off the UI thread**, five times a second when open, once a second as a pill, and never when tucked.
- **A thumbnail cache on disk**, so each large wallpaper preview is decoded only once.
- **A scrolling bug.** Switching tabs during a smooth scroll left the scroll loop running forever, which redrew the
  whole app every frame. This was the main source of lag.

## Code guide

| Path | What it does |
|---|---|
| `MainWindow.xaml(.cs)` | The island's window: layout, setup and placement on the screen |
| `MainWindow.States.cs` | Pill, open panel, pop-up, tucked and hidden, and the moves between them |
| `MainWindow.Geometry.cs`, `MainWindow.Glass.cs` | Springs and frame loop; screen capture thread and glass |
| `MainWindow.Input.cs`, `MainWindow.Scripted.cs` | Mouse and keyboard; the developer options below |
| `Core/BackdropCapture.cs` | Screen capture, blur and refraction |
| `Core/Spring.cs` | Spring physics |
| `Core/Installer.cs`, `Core/StartupTask.cs` | Self-install, uninstall and start at sign-in |
| `Core/Settings.cs`, `Core/ColorMath.cs`, `Core/TrackText.cs`, `Core/DisplayChoice.cs` | Settings file, accent colours, song title matching, choice of monitor |
| `Services/` | Wallpaper Engine, Windows theme, media controls, volume, Gemini |
| `ViewModels/` | The state behind each tab, and the actions the assistant can take |
| `tests/` | Tests for the parts that need no window |

```
dotnet test tests/GlassIsland.Tests
```

The tests run on any system, and the app also compiles on Linux and macOS, but it only runs on Windows.

Developer options:

| Option | Effect |
|---|---|
| `--snapshot <dir> [--demo] [--backdrop <image>]` | Saves a picture of every state and exits. `--demo` uses made-up data |
| `--clip <dir> [--backdrop <image>]` | Records a short tour with made-up data as numbered pictures. Screen recorders can't see the island while liquid glass is on |
| `--bench <report.txt>` | Runs the window through every state and writes frame times, CPU and memory |
| `--ask "<prompt>"` | Sends a prompt to the assistant and logs the reply. The actions it takes are real |
| `GI_TRACE=1` | Environment variable that logs state changes |

## Licence

[MIT](LICENSE)
