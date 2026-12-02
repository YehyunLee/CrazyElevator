#!/bin/zsh
# Runs one trailer take: capture.sh configs/<take>.json
# Screen takes ("screen": true) record the real window, so the window is opened at 1920x1080 pixels.
# caffeinate keeps the display awake: a sleeping display stalls the player's frames.
cd "${0:A:h}"
name="${1:t:r}"
mkdir -p logs
resolved="$PWD/logs/$name.config.json"
python3 - "$1" "$resolved" <<'PY'
import json, shutil, sys, pathlib
c = json.loads(open(sys.argv[1]).read())
c['outDir'] = str(pathlib.Path(c['outDir']).resolve())
c.setdefault('ffmpeg', shutil.which('ffmpeg') or 'ffmpeg')
open(sys.argv[2], 'w').write(json.dumps(c))
PY
size=(960 540)
grep -q '"screen": true' "$1" && size=(${WIN_W:-1920} ${WIN_H:-1080})
BIN=${PWD:h}/Builds/Trailer/CrazyElevatorTrailer.app/Contents/MacOS/CrazyElevatorTrailer
caffeinate -d -i "$BIN" -screen-width $size[1] -screen-height $size[2] -screen-fullscreen 0 -popupwindow \
  -trailer "$resolved" -logFile "$PWD/logs/$name.log" >/dev/null 2>&1
grep "\[Trailer\]" "logs/$name.log" | tail -3
grep -E "Exception|error CS" "logs/$name.log" | head -5
