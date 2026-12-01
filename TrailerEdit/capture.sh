#!/bin/zsh
# Runs one trailer take: capture.sh configs/<take>.json
# The capture player (Builds/Trailer, made by build.sh) runs in the background without taking focus;
# caffeinate keeps the display awake, because a sleeping display stalls the player's frames.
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
APP=${PWD:h}/Builds/Trailer/CrazyElevatorTrailer.app
caffeinate -d -i open -n -W -g -a "$APP" --args -screen-width 960 -screen-height 540 -screen-fullscreen 0 \
  -trailer "$resolved" -logFile "$PWD/logs/$name.log"
grep "\[Trailer\]" "logs/$name.log" | tail -3
grep -E "Exception|error CS" "logs/$name.log" | head -5
