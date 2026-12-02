#!/bin/zsh
# Builds the trailer capture player (macOS) from this project in batch mode.
# Close the Unity editor on this project first: batch mode cannot open a project that is already open.
cd "${0:A:h}/.."
/Applications/Unity/Hub/Editor/6000.6.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath "$PWD" \
  -buildTarget OSXUniversal -executeMethod CrazyElevator.Trailer.EditorTools.TrailerBuild.BuildMac \
  -logFile "$PWD/TrailerEdit/logs/build.log"
rc=$?
grep -E "\[TrailerBuild\]|error CS" "$PWD/TrailerEdit/logs/build.log" | head -20
exit $rc
