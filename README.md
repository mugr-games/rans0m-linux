# RANS0M — Linux / Arch port

An unofficial Linux port of **[RANS0M by Ixar](https://github.com/Ixars/ransomdoors)**, a fan-made
recreation of the RANSOM (A-90) entity from the Roblox game *Doors* as a desktop prank game.

RANSOM's face randomly pops up on your screen. **Stop moving your mouse and stay off the keyboard.**
If you move, it "infects" your desktop: gold coin files (`.gold1`–`.gold6`) are hidden in your user
folders, your wallpaper turns dark red, your cursor changes, and taunt windows start popping up. Drag
enough coins onto the ransom window to pay before the timer runs out. A rare `.crucifix` file clears it instantly.

It's a game, not malware: it only ever creates and deletes its own `.gold*`/`.crucifix` files, and
everything it changes (wallpaper, cursor, file icons) is put back when the ransom ends, when you quit,
or the next time it starts if it was killed.

## Install

### Linux Mint, Ubuntu, Fedora... (any distro)

Grab `rans0m-linux-x64.tar.gz` (prebuilt, nothing else to install) and run:

```sh
tar xf rans0m-linux-x64.tar.gz
cd rans0m-linux-x64
./install.sh
```

It installs for your user only (no sudo) into `~/.local/share/rans0m` and adds RANS0M to the app menu.
Sound plays through OpenAL if it's installed, otherwise through your system's own player
(`paplay`/`pw-play`/`aplay`, already there on Mint, Ubuntu, Fedora and most KDE/GNOME installs).
Remove it with `~/.local/share/rans0m/uninstall.sh`.

From the source folder instead, `./install.sh` builds it first (needs the .NET SDK,
`sudo apt install dotnet-sdk-8.0` on Mint/Ubuntu).

### Arch

```sh
cd ransomdoors-arch
makepkg -si
```

This builds a self-contained .NET app (needs `dotnet-sdk` at build time only) into `/usr/lib/rans0m`,
with a `rans0m` command and an app-menu entry.

## Running

Start **RANS0M** from your app menu (or run `rans0m`). It lives in the system tray.
RANSOM then shows up on its own at a random moment, by default anywhere from 5 seconds to 10 minutes
after the last one (change "Spawn delay" in the configuration). **No tray (stock GNOME)?**
Launch RANS0M again, or right-click its icon in the dock/app grid, to get the configuration or quit.

Tray icon menu:

- **Configuration**: same options as the Windows version (spawn delays, duration, ransom amount, drawer mode,
  crucifix/honeypot chances, A-90 mode, and the opt-in death consequences)
- **Close**

Command line:

| Command | What it does |
|---|---|
| `rans0m` | start in the tray (if already running: open the configuration) |
| `rans0m --config` | open the configuration |
| `rans0m --spawn` | trigger a ransom right away |
| `rans0m --quit` | close the running copy (cleans everything up) |
| `rans0m --cleanup` | delete every coin, restore wallpaper/cursor/file icons, then exit |
| `rans0m --doctor` | check sound, mouse/keyboard detection and coin file icons, and say what's missing |
| `rans0m --uninstall-helpers` | same, and remove the GNOME helper extension |

Files:

- Config: `~/.config/rans0m/ransomconfig.json`
- State and log (what to undo, `rans0m.log`): `~/.local/state/rans0m/`

## Read this before running it

Failing to pay just resets everything by default. In the config window you can **opt in** to
"Shut down on death" (`systemctl poweroff`) or "Custom command on death" (runs your command with `/bin/sh -c`).
Both are off by default. Only turn them on for your own machine, after saving your work. Don't run this on
someone else's computer without them knowing exactly what it does.

## Desktop support

Built for: **KDE Plasma 6**, **Linux Mint Cinnamon** and **GNOME** (Arch, Ubuntu, Fedora...). Other desktops mostly work too.

| | KDE Plasma (Wayland) | Cinnamon (Mint, X11) | GNOME (Wayland) |
|---|---|---|---|
| Overlay, taunts, ransom window, sounds | ✓ (via XWayland) | ✓ | ✓ (via XWayland) |
| "Don't move" detection: mouse | ✓ through a temporary KWin script | ✓ | ✓ after one re-login (helper extension) |
| "Don't move" detection: keyboard | only with the `input` group | ✓ | modifier keys; all keys with the `input` group |
| Dark red wallpaper (restored after) | ✓ per desktop, slideshows too | ✓ | ✓ (light + dark) |
| Infected system cursor | ✓ | ✓ | ✓ |
| Coin icons in the file manager | ✓ Dolphin | ✓ Nemo | ✓ Nautilus |
| Drag & drop / Ctrl+V coins | ✓ | ✓ | ✓ |
| Tray icon | ✓ | ✓ | needs AppIndicator extension (Ubuntu has it); otherwise relaunch / right-click the app icon |

Also supported for wallpaper/cursor: Budgie, Pantheon, MATE, XFCE, plus `swww` and `feh` for wallpaper only.

### KDE Plasma

Nothing to set up. On Wayland, apps can't see the mouse, so during the 0.5 s "don't move" window RANS0M loads
a tiny KWin script that tells it when the cursor moves, then unloads it.

### GNOME

On Wayland, apps can't see the mouse and GNOME has no scripting. On first start RANS0M installs a ~20-line
helper extension (`rans0m-pointer@rans0m.github.io`) that answers "where is the pointer?" over D-Bus.
GNOME only loads new extensions at login, so **log out and back in once**. You get a notification about it.
`rans0m --uninstall-helpers` (or `uninstall.sh`) removes it.

### Linux Mint (Cinnamon)

Cinnamon runs on X11, so everything works out of the box.

### Full keyboard detection on Wayland (optional)

To also catch key presses on Wayland, let RANS0M read `/dev/input`:

```sh
sudo usermod -aG input $USER   # then log out and back in
```

Heads up: membership in `input` lets any program you run read raw keyboard input.

### No compositor

On a bare X11 window manager without a compositor (e.g. i3 without picom), transparent windows render black.
RANS0M detects this and only shows the overlay while the jumpscares play, so you never lose your screen. Run
`picom` for the full effect.

## Paying the ransom

Drag `.gold` files from your file manager onto the red ransom window. You can also copy them
(<kbd>Ctrl</kbd>+<kbd>C</kbd> in the file manager), click the ransom window and press <kbd>Ctrl</kbd>+<kbd>V</kbd>.

## What changed from the Windows version

This port is a rewrite of the platform layer. The game logic, timings, values and assets are the original's.

- **UI**: WPF → [Avalonia](https://avaloniaui.net/) 12 (cross-platform .NET UI), all windows rebuilt in code.
  Pop ups draw their own title bar with no close button, like the original's hidden system menu.
- **GIFs**: XamlAnimatedGif → a small streaming GIF player on SkiaSharp (decodes frame by frame, so the
  1000×1000×343-frame crucifix animation doesn't need gigabytes of RAM).
- **Audio**: NAudio/WaveOut → OpenAL (`openal`, plays through PipeWire/PulseAudio/ALSA), falling back to
  `paplay`/`pw-play`/`aplay`/`ffplay` when OpenAL isn't installed (and MCI on Windows).
  `RANS0M_AUDIO=openal|player|mci|none` forces one.
- **"Don't move" detection**: Windows keyboard hook + `Cursor.Position` → X11 `XQueryPointer`/`XQueryKeymap`
  polling, a temporary KWin script on KDE Wayland, a small GNOME Shell helper extension on GNOME Wayland, and
  evdev (`/dev/input`) when it's readable.
- **Click-through overlay / always on top**: `WS_EX_TRANSPARENT`, `SetWindowPos` → empty X11 input shape
  (XShape) and `XRaiseWindow`.
- **Coin encryption**: DPAPI (`ProtectedData`) → AES-GCM with a per-user key in `~/.local/state/rans0m/coin.key`.
- **Registry** (coin list, file associations) → a JSON state file, plus a shared-mime-info package and
  hicolor mimetype icons in `~/.local/share` for the coin icons.
- **Wallpaper / cursor**: `SystemParametersInfo`/`SetSystemCursor` → per-desktop backends (see table), a
  generated Xcursor theme for the cursor, and originals saved so they come back even after a crash.
- **Death**: `cmd.exe /c` → `/bin/sh -c`; `shutdown /s /t 0` → `systemctl poweroff`.
- **Drawer mode**: opens the drawers with `xdg-open` (closing the file manager window afterwards isn't possible
  generically, the folder is just deleted).
- Coins are no longer hidden in dot-folders or symlinked folders, and RANS0M no longer deletes pre-existing
  empty folders it dropped coins into.
- Added: `--doctor`, `--cleanup`, `--spawn`, `--config`, `--quit` (relaunching opens the config, for desktops without a tray),
  app-icon right-click actions, a per-user `install.sh` for non-Arch distros, a single-instance lock, cleanup on SIGTERM/SIGINT/SIGHUP, a log file, and a
  Ctrl+V way to pay.

For testing, `RANS0M_ALWAYS_CAUGHT=1 rans0m --spawn` always counts as "moved".

## Credits

- **Original RANS0M**: made by **Ixar**: <https://github.com/Ixars/ransomdoors>. This port keeps the
  original license ([LICENSE.md](LICENSE.md), RENC-1.0): free, non-commercial, credit required, no reselling.
- **Doors** is made by **LSPLASH**. The RANSOM/A-90 entity, its name, look and concept are their work. This is
  an unofficial fan project, not affiliated with or endorsed by LSPLASH. Go play the real game.
- Sound effects and images are from the game, via the wikis (as in the original project).
- Built with [Avalonia](https://avaloniaui.net/), [SkiaSharp](https://github.com/mono/SkiaSharp) and
  [OpenAL Soft](https://openal-soft.org/).
