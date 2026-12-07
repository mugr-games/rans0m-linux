#!/bin/sh
# RANS0M (Linux port) installer for any distro: Linux Mint, Ubuntu, Fedora, Arch...
# Installs for the current user only (no sudo needed): ~/.local/share/rans0m + app menu entry.
set -e

here="$(cd "$(dirname "$0")" && pwd)"
data="${XDG_DATA_HOME:-$HOME/.local/share}"
dest="$data/rans0m"
bindir="$HOME/.local/bin"

if [ -x "$here/app/rans0m" ]; then
    src="$here/app"                       # prebuilt download
elif command -v dotnet >/dev/null 2>&1; then
    echo ":: Building from source..."
    case "$(uname -m)" in aarch64|arm64) rid=linux-arm64 ;; *) rid=linux-x64 ;; esac
    DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 AVALONIA_TELEMETRY_OPTOUT=1 \
        dotnet publish "$here/rans0m.csproj" -c Release -r "$rid" --self-contained true \
        -p:DebugType=none -o "$here/.publish"
    src="$here/.publish"
else
    echo "No prebuilt app/ folder and no .NET SDK found."
    echo "Either use the prebuilt rans0m-linux-x64 download, or install the .NET SDK"
    echo "(Mint/Ubuntu: sudo apt install dotnet-sdk-8.0) and run this again."
    exit 1
fi

# Stop a running copy first
[ -x "$dest/rans0m" ] && "$dest/rans0m" --quit >/dev/null 2>&1 || true

rm -rf "$dest"
mkdir -p "$dest" "$bindir" "$data/applications"
cp -a "$src/." "$dest/"
chmod +x "$dest/rans0m"
cp "$here/Assets/CD-1.png" "$dest/rans0m.png" 2>/dev/null || cp "$src/rans0m.png" "$dest/rans0m.png" 2>/dev/null || true
cp "$here/uninstall.sh" "$dest/uninstall.sh" 2>/dev/null && chmod +x "$dest/uninstall.sh" || true
ln -sf "$dest/rans0m" "$bindir/rans0m"

desktop="$here/rans0m.desktop"
[ -f "$desktop" ] || desktop="$src/rans0m.desktop"
sed -e "s|^Exec=rans0m|Exec=\"$dest/rans0m\"|" -e "s|^Icon=rans0m|Icon=$dest/rans0m.png|" \
    "$desktop" > "$data/applications/rans0m.desktop"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$data/applications" >/dev/null 2>&1 || true

echo ":: Installed to $dest"
echo ":: Start RANS0M from your app menu (or run: rans0m). It lives in the system tray;"
echo "   running it again (or right-clicking its icon) opens the configuration."

# Sound: OpenAL if it's there, otherwise the system's own player (paplay / pw-play / aplay)
if ! { /sbin/ldconfig -p 2>/dev/null || ldconfig -p 2>/dev/null; } | grep -q 'libopenal\.so\.1'; then
    player=""
    for p in paplay pw-play aplay ffplay; do
        if command -v "$p" >/dev/null 2>&1; then player="$p"; break; fi
    done
    echo
    if [ -n "$player" ]; then
        echo ":: Sound will play through $player. (Installing OpenAL is a bit smoother, optional:)"
    else
        echo "!! Nothing to play sound with. Install OpenAL:"
    fi
    if command -v apt >/dev/null 2>&1; then echo "     sudo apt install libopenal1"
    elif command -v pacman >/dev/null 2>&1; then echo "     sudo pacman -S openal"
    elif command -v dnf >/dev/null 2>&1; then echo "     sudo dnf install openal-soft"
    elif command -v zypper >/dev/null 2>&1; then echo "     sudo zypper install libopenal1"
    else echo "     (your distro's openal / openal-soft package)"; fi
fi

echo
echo ":: Something not working (no sound, never catches you, no coin icons)? Run: rans0m --doctor"

case "${XDG_CURRENT_DESKTOP:-}" in
    *GNOME*|*gnome*)
        if [ "${XDG_SESSION_TYPE:-}" = "wayland" ]; then
            echo
            echo ":: GNOME on Wayland: on first start RANS0M installs a tiny helper extension so it can see"
            echo "   the mouse. Log out and back in once after starting it the first time."
        fi ;;
esac
