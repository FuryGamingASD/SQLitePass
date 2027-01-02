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
chromium_extension_install="$extension_install/Chromium"
firefox_extension_install="$extension_install/Firefox"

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
copy_extension_package() {
  local destination="$1"
  local manifest_name="$2"
  mkdir -p "$destination"
  while IFS= read -r -d '' source_file; do
    local relative_path="${source_file#"$extension_source/"}"
    [[ "$relative_path" == "manifest.json" || "$relative_path" == "manifest.firefox.json" || "$relative_path" == test || "$relative_path" == test/* ]] && continue
    mkdir -p "$destination/$(dirname -- "$relative_path")"
    cp -a "$source_file" "$destination/$relative_path"
  done < <(find "$extension_source" -mindepth 1 -maxdepth 1 -print0)
  if [[ ! -f "$extension_source/$manifest_name" ]]; then
    printf 'Browser extension manifest is missing: %s\n' "$extension_source/$manifest_name" >&2
    exit 1
  fi
  cp -f "$extension_source/$manifest_name" "$destination/manifest.json"
}

copy_extension_package "$chromium_extension_install" manifest.json
copy_extension_package "$firefox_extension_install" manifest.firefox.json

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
printf 'Load the unpacked extension from %s in Chrome or Edge.\n' "$chromium_extension_install"
printf 'Load the unpacked extension from %s in Firefox.\n' "$firefox_extension_install"
