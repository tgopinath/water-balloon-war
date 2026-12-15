#!/usr/bin/env bash
# Water Balloon War batch commands (Unity 6, installed via Unity Hub).
#   Tools/unity.sh setup        # rebuild materials, prefabs, Splash Lagoon scene from Assets/Art
#   Tools/unity.sh playtest     # play-mode tests (boots the arena, plays a full round) -> Logs/playtests.xml
#   Tools/unity.sh screenshots  # Documentation/Screenshots/*.png
#   Tools/unity.sh apk          # Builds/Android/WaterBalloonWar-<ver>.apk
#   Tools/unity.sh blender      # rebuild own props from Blender/build_waterpark.py
#   Tools/unity.sh online       # two-player test over Photon: headless Mac host + client play test -> Logs/online.xml, Logs/host.log
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
EDITOR_DIR="${UNITY_EDITOR:-$(ls -d /Applications/Unity/Hub/Editor/6000.* 2>/dev/null | sort -V | tail -1)}"
UNITY="$EDITOR_DIR/Unity.app/Contents/MacOS/Unity"
BLENDER="${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}"
mkdir -p "$ROOT/Logs"
case "${1:-setup}" in
  setup)       "$UNITY" -batchmode -nographics -projectPath "$ROOT" -executeMethod WaterBalloonWar.EditorTools.ProjectSetup.ApplyBatch -logFile "$ROOT/Logs/setup.log" ;;
  playtest)    "$UNITY" -batchmode -projectPath "$ROOT" -runTests -testPlatform PlayMode -testResults "$ROOT/Logs/playtests.xml" -logFile "$ROOT/Logs/playtests.log" ;;
  screenshots) "$UNITY" -batchmode -projectPath "$ROOT" -executeMethod WaterBalloonWar.EditorTools.BuildScript.CaptureScreenshots -logFile "$ROOT/Logs/screenshots.log" ;;
  apk)         "$UNITY" -batchmode -quit -projectPath "$ROOT" -buildTarget Android -executeMethod WaterBalloonWar.EditorTools.BuildScript.BuildAndroidApk -logFile "$ROOT/Logs/build.log" ;;
  blender)     "$BLENDER" -b --factory-startup -P "$ROOT/Blender/build_waterpark.py" ;;
  online)
    "$UNITY" -batchmode -quit -projectPath "$ROOT" -buildTarget OSXUniversal -executeMethod WaterBalloonWar.EditorTools.BuildScript.BuildMacHost -logFile "$ROOT/Logs/machost.log"
    SESSION="wb-test-$(date +%s)"
    "$ROOT"/Builds/MacHost/WaterBalloonHost.app/Contents/MacOS/* -batchmode -nographics -kkHost "$SESSION" -kkWaitFor 2 -logFile "$ROOT/Logs/host.log" >/dev/null 2>&1 &
    HOST=$!; sleep 15
    WB_SESSION="$SESSION" "$UNITY" -batchmode -projectPath "$ROOT" -runTests -testPlatform PlayMode -testFilter OnlineJoinTest -testResults "$ROOT/Logs/online.xml" -logFile "$ROOT/Logs/online.log" || true
    kill $HOST 2>/dev/null || true
    grep "\[WB\]" "$ROOT/Logs/online.log" "$ROOT/Logs/host.log" ;;
  *) echo "unknown command: $1"; exit 1 ;;
esac
