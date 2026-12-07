#!/bin/sh
# Removes RANS0M installed with install.sh (and everything it left on the system)
data="${XDG_DATA_HOME:-$HOME/.local/share}"
dest="$data/rans0m"

if [ -x "$dest/rans0m" ]; then
    "$dest/rans0m" --quit >/dev/null 2>&1 || true
    sleep 1
    "$dest/rans0m" --uninstall-helpers || true
fi

rm -rf "$dest"
rm -f "$HOME/.local/bin/rans0m" "$data/applications/rans0m.desktop"
rm -rf "${XDG_CONFIG_HOME:-$HOME/.config}/rans0m" "${XDG_STATE_HOME:-$HOME/.local/state}/rans0m" "${XDG_CACHE_HOME:-$HOME/.cache}/rans0m"
echo ":: RANS0M removed."
