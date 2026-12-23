# profile.sh [seconds] : flies over the open map (out/fly.txt) and has the engine's profiler record it; out/profile.json, out/frames.json
T="$(cd "$(dirname "$0")" && pwd)"; CLI="/c/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe"
bash "$T/run.sh" "$T/measure/glide.cs" & sleep 5
"$CLI" --call profiler_capture "{\"seconds\":${1:-3},\"limit\":40}" > "$T/out/profile.json"
"$CLI" --call profiler_frames '{"limit":4}' > "$T/out/frames.json"; wait
