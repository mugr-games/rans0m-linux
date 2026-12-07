# Linux/Arch port of RANS0M (original by Ixar: https://github.com/Ixars/ransomdoors)
# Build from this folder with:  makepkg -si
pkgname=rans0m
pkgver=2.1.0
pkgrel=1
pkgdesc="Fan-made recreation of the RANSOM (A-90) entity from Roblox Doors as a desktop prank game (unofficial Linux port)"
arch=('x86_64' 'aarch64')
url="https://github.com/Ixars/ransomdoors"
license=('LicenseRef-RENC-1.0')
depends=('openal' 'libx11' 'libxext' 'libxi' 'libxrandr' 'libxcursor' 'libice' 'libsm'
         'fontconfig' 'shared-mime-info' 'xdg-utils' 'openssl' 'zlib' 'gcc-libs' 'glibc')
makedepends=('dotnet-sdk')
optdepends=('xorg-xwayland: needed on Wayland sessions (Avalonia runs through XWayland)'
            'ttf-dejavu: monospace font used by the ransom note'
            'gnome-shell-extension-appindicator: tray icon on GNOME'
            'swww: wallpaper effect on Hyprland/sway'
            'feh: wallpaper effect on i3/bspwm/openbox')
options=('!strip' '!debug')
install=rans0m.install

build() {
  cd "$startdir"
  export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 AVALONIA_TELEMETRY_OPTOUT=1

  local rid=linux-x64
  [[ $CARCH == aarch64 ]] && rid=linux-arm64

  dotnet publish rans0m.csproj -c Release -r "$rid" --self-contained true \
    -p:DebugType=none -p:DebugSymbols=false -o "$srcdir/publish"
}

package() {
  cd "$startdir"

  install -d "$pkgdir/usr/lib/$pkgname" "$pkgdir/usr/bin"
  cp -a "$srcdir/publish/." "$pkgdir/usr/lib/$pkgname/"
  ln -s "/usr/lib/$pkgname/rans0m" "$pkgdir/usr/bin/rans0m"

  install -Dm644 rans0m.desktop "$pkgdir/usr/share/applications/rans0m.desktop"
  install -Dm644 Assets/CD-1.png "$pkgdir/usr/share/pixmaps/rans0m.png"
  install -Dm644 LICENSE.md "$pkgdir/usr/share/licenses/$pkgname/LICENSE.md"
  install -Dm644 README.md "$pkgdir/usr/share/doc/$pkgname/README.md"
}
