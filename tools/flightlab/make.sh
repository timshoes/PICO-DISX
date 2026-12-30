#!/bin/bash
# Builds Builds/FlightLab/FlightLab.exe: a small PC program to try the disc flight with the keyboard.
# It is its own small Unity project (in Builds/, not in git) that takes the flight code and the disc
# assets straight from the game, because the game's own project does not build for Windows (one of
# PICO's packages, com.unity.formats.usd, uses editor-only code there).
set -e
UNITY="${UNITY:-D:/Unity/Editors/6000.3.25f1/6000.3.25f1/Editor/Unity.exe}"
root="$(cd "$(dirname "$0")/../.." && pwd -W)"; g="$root/DiscGolf/Assets/_Project"; p="$root/Builds/FlightLabProject"
if [ ! -d "$p/ProjectSettings" ]; then
  mkdir -p "$p/Assets" "$p/Packages"
  "$UNITY" -batchmode -quit -createProject "$p" -logFile "$root/Builds/flightlab-create.log"
fi
cat > "$p/Packages/manifest.json" <<JSON
{ "dependencies": { "com.unity.inputsystem": "$(grep -o '"com.unity.inputsystem": "[^"]*"' "$root/DiscGolf/Packages/manifest.json" | cut -d'"' -f4)",
  "com.unity.modules.imgui": "1.0.0", "com.unity.modules.physics": "1.0.0", "com.unity.modules.audio": "1.0.0",
  "com.unity.modules.screencapture": "1.0.0", "com.unity.modules.jsonserialize": "1.0.0" } }
JSON
sed -i 's/activeInputHandler: .*/activeInputHandler: 1/' "$p/ProjectSettings/ProjectSettings.asset"
rm -rf "$p/Assets/Game" "$p/Assets/Resources"
mkdir -p "$p/Assets/Game" "$p/Assets/Editor" "$p/Assets/Resources"
cp "$g"/Scripts/Flight/*.cs "$g"/Scripts/Flight/*.cs.meta "$g"/Scripts/Throwing/ThrowMath.cs "$g"/Scripts/Throwing/ThrowRelease.cs "$root/tools/flightlab/FlightLab.cs" "$p/Assets/Game/"
cp -r "$g/Resources/Discs" "$p/Assets/Resources/"
cp "$root/tools/flightlab/LabBuilder.cs" "$p/Assets/Editor/"
"$UNITY" -batchmode -quit -projectPath "$p" -buildTarget Win64 -executeMethod LabBuilder.Build -logFile "$root/Builds/flightlab.log" || { grep -a "error CS\|\[DISX\]\|rror building" "$root/Builds/flightlab.log" | sort -u; exit 1; }
grep -a "\[DISX\] Flight lab" "$root/Builds/flightlab.log"
