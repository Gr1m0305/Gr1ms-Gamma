# Gr1m's Gamma

Per-game display presets for Windows. Make a profile for a game, give it as many presets as you like (shadow boost,
vibrant, night…), and they switch on by themselves when the game is in front and off when you leave it. In game, a
hotkey cycles through the presets.

![Main window](docs/screenshots/main-window.png)

## Before and after

Every preset has a live before/after preview: drag across the picture to compare. It previews on real night photos,
on a screenshot of your own game (taken automatically after it has been in front for 10 seconds), or on any picture
you choose. **Preview on my screen** shows the preset on your monitors while you tune it.

![Night alley with Shadow boost](docs/screenshots/alley-shadow-boost.jpg)
![Dark street with Shadow boost](docs/screenshots/street-shadow-boost.jpg)
![Neon street with Vibrant](docs/screenshots/neon-vibrant.jpg)
![Neon street with Night (warm)](docs/screenshots/neon-night-warm.jpg)

## Features

- **Per-app profiles.** *Add app* lists the apps running now (fullscreen games first), or you can browse for an
  .exe, or drop an .exe or shortcut on the window. The preset applies while the game is open, on the monitor it is
  on; your other monitors keep the Desktop profile. (Switch off *Keep on alt-tab* to apply it only while the game is
  in front.) A launcher's profile also covers the Unreal Engine game it starts (`Game-Win64-Shipping.exe`).
- **Several presets per app, cycled by hotkey.** Ctrl+Alt+G goes to the next preset and Ctrl+Alt+Shift+G to the
  previous one, while Ctrl+Alt+H switches all effects on or off. A small note at the top of the game's monitor says
  which preset is on. The chosen preset is remembered for next time. All three keys can be changed in Settings.
- **Desktop profile** for when no game is in front, for example a warm preset for the evening.
- **Sliders:** gamma, brightness, contrast, black level, highlights, vibrance, color temperature (1000–10000 K),
  tint and the red, green and blue channels. Double-click a slider, or click *Reset*, to put it back.
- **New preset menu.** A new app starts with one Normal preset. *New preset* adds a blank one, a pasted code, or a
  premade one (Shadow boost, Max visibility, Vibrant, Crisp, Night (warm), Cool), each shown on your preview picture.
  Duplicate, rename, reorder and delete presets as you like.
- **Share presets as codes.** *Copy code* copies the selected preset as one line of text (`GG1-…`). *Copy all
  presets* copies all of a profile's presets as one code; *Paste a profile code* (under *Add app*) turns it into a
  profile for the app you pick. A code holds only preset names and slider values, never an app, a file path or
  anything else from your PC.
- **Quick controls in the notification area.** Click the icon for a panel: effects on/off, the presets of the game
  in use as picture tiles, quick gamma, brightness, vibrance and temperature sliders, the everyday switches, and
  Quit. Closing the window keeps presets switching; double-click the icon to open it again.
- **Starts with Windows** by default (Settings → *Start with Windows* turns it off).
- **Updates itself.** It checks GitHub for a new release every few hours, downloads and verifies it, and installs it
  quietly when no game profile is in use. *Update automatically* in Settings turns that off.
- **Puts everything back** when it quits, and on the next start if it ever crashed.

<img src="docs/screenshots/tray.png" alt="Tray panel" width="340"> <img src="docs/screenshots/new-preset-menu.png" alt="New preset menu" width="390">

![Settings](docs/screenshots/settings.png)

## Install

Download **Gr1msGamma-Setup.exe** from the [latest release](https://github.com/Gr1m0305/Gr1ms-Gamma/releases/latest)
and run it. The setup wizard installs for your Windows user only (no admin rights) into
`%LOCALAPPDATA%\Programs\Gr1m's Gamma`, adds a Start menu shortcut (and a desktop one if you want), and starts the app
with Windows unless you switch that off. The
setup file is not code-signed, so Windows SmartScreen may ask you to confirm (*More info* → *Run anyway*).

Uninstall from Windows Settings → Apps. Your profiles stay in `%LOCALAPPDATA%\Gr1msGamma` unless you tick the box to
remove them.

## How it works, and its limits

- **Light and color temperature** use the monitor's gamma table (the same Windows feature night-light apps use).
  It doesn't touch the game's files or memory: no injection and no overlay hooks.
- Windows refuses very strong gamma changes unless that is allowed once with admin rights: Settings → *Full gamma
  range* → *Allow stronger presets*. Until then the app applies as much of the preset as Windows accepts and says so.
- **Vibrance** uses the AMD driver's own saturation control when every monitor is on an AMD GPU (works in every game
  mode). Otherwise it uses a Windows full-screen color filter, which covers borderless and windowed games but not
  exclusive fullscreen.
- Monitors in **HDR** mode, remote desktop sessions and some virtual displays have no gamma table, so light and
  color presets can't change them. Settings → *Monitors* shows which ones.
- Games in exclusive fullscreen draw over the on-screen preset note.

## Build

Needs the .NET 8 SDK or newer, on Windows.

```powershell
dotnet build Gr1msGamma.slnx
dotnet test Gr1msGamma.slnx
dotnet publish src/Gr1msGamma.App -c Release -p:PublishProfile=SingleFile   # publish/Gr1msGamma-Setup.exe
```

The published exe runs as the setup wizard when its file name contains "setup" (or with `--setup`). Other switches:
`--tray` starts hidden, `--data-dir <folder>` keeps settings elsewhere, and `--screenshots <folder>` renders the
pictures in `docs/screenshots` without touching your monitors.

To release, push a `vX.Y.Z` tag: [the release workflow](.github/workflows/release.yml) tests, publishes and creates
the GitHub release with `Gr1msGamma-Setup.exe`, which installed copies pick up as an update.

## Credits

- Sample photos: CC0 photos from Wikimedia Commons, listed in
  [Assets/Samples/CREDITS.md](src/Gr1msGamma.App/Assets/Samples/CREDITS.md).
- [Inter](https://rsms.me/inter/) typeface, SIL Open Font License.
