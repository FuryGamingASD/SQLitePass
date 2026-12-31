#!/usr/bin/env bash
set -euo pipefail

script_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
repository_root="$(cd -- "$script_dir/.." && pwd)"
project="$repository_root/SQLitePass.BrowserNativeHost/SQLitePass.BrowserNativeHost.csproj"
host_id="org.sqlitepass.browser"
extension_id="ahopbmjjdohbgmkgicjllehiiklajlkg"
firefox_extension_id="sqlitepass-browser@sqlitepass.local"
install_root="${XDG_DATA_HOME:-$HOME/.local/share}/sqlitepass/browser-native-host"
extension_source="$script_dir/extension"
extension_install="${XDG_DATA_HOME:-$HOME/.local/share}/sqlitepass/browser-extension"

if [[ -x "$script_dir/native-host/SQLitePass.BrowserNativeHost" ]]; then
  mkdir -p "$install_root"
  cp -a "$script_dir/native-host/." "$install_root/"
else
  dotnet publish "$project" --configuration Release --runtime linux-x64 --self-contained true \
    --output "$install_root"
fi
host_path="$install_root/SQLitePass.BrowserNativeHost"
if [[ ! -d "$extension_source" ]]; then
  printf 'Browser extension sources are missing: %s\n' "$extension_source" >&2
  exit 1
fi
mkdir -p "$extension_install"
cp -a "$extension_source/." "$extension_install/"

for browser_dir in \
  "${XDG_CONFIG_HOME:-$HOME/.config}/google-chrome/NativeMessagingHosts" \
  "${XDG_CONFIG_HOME:-$HOME/.config}/microsoft-edge/NativeMessagingHosts"; do
  mkdir -p "$browser_dir"
  manifest="$browser_dir/$host_id.json"
  cat > "$manifest" <<EOF
{
  "name": "$host_id",
  "description": "SQLitePass user-confirmed browser fill",
  "path": "$host_path",
  "type": "stdio",
  "allowed_origins": ["chrome-extension://$extension_id/"]
}
EOF
done

firefox_dir="${HOME}/.mozilla/native-messaging-hosts"
mkdir -p "$firefox_dir"
cat > "$firefox_dir/$host_id.json" <<EOF
{
  "name": "$host_id",
  "description": "SQLitePass user-confirmed browser fill",
  "path": "$host_path",
  "type": "stdio",
  "allowed_extensions": ["$firefox_extension_id"]
}
EOF

chmod 700 "$host_path"
printf 'Installed the per-user SQLitePass native host for Chrome, Edge and Firefox.\n'
printf 'Load the unpacked extension from %s in each browser.\n' "$extension_install"
