#!/usr/bin/env bash
# Guided native Mac App Store screenshots. Run on a Mac after building the Mac Catalyst app.
# Usage: app/tools/store/capture-native-macos.sh <path-to-SyntaxKeyboard.App.app> [output-folder]
# Terminal needs Accessibility (to size the window) and Screen Recording permission.
set -euo pipefail

app_path="${1:?Pass the built .app bundle}"
out="${2:-$(cd "$(dirname "$0")/../.." && pwd)/artifacts/native-macos-captures}"
mkdir -p "$out"
name="$(defaults read "$app_path/Contents/Info" CFBundleName)"

open -n "$app_path"
sleep 4
# 1440x900 points, including the title bar, captures at 2880x1800 on Retina (1440x900 otherwise).
osascript -e "tell application \"System Events\" to tell process \"$name\" to set position of window 1 to {0, 25}" \
          -e "tell application \"System Events\" to tell process \"$name\" to set size of window 1 to {1440, 900}"

steps=(
  "01-keyboard|Choose Try demo, then select Key 1."
  "02-profiles|Gallery: create the VS Code / macOS starter, then open Profiles and select it."
  "03-gallery|Open Gallery, pick macOS, and select the VS Code starter."
  "04-lighting|Open Lighting and select Breathing / Calm."
  "05-app-switching|Open App switching, choose Add app and add Visual Studio Code (Slot 1) and Microsoft Teams (Slot 2). Close the app list before capturing (don't save)."
)
for step in "${steps[@]}"; do
  file="${step%%|*}"
  read -r -p "${step#*|} Press Enter, then click the Syntax Keyboard window. " _
  screencapture -o -W -x "$out/$file.png"
  echo "Saved $out/$file.png ($(sips -g pixelWidth -g pixelHeight "$out/$file.png" | awk '/pixel/ {printf $2" "}'))"
done
echo "Import with: python app/tools/store/generate_assets.py --native-platform macos --native-directory \"$out\""
