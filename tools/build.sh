# build.sh : writes the installable mount to build/Marathon from the open editor's compiled code
T="$(cd "$(dirname "$0")" && pwd)"; bash "$T/run.sh" save.cs; mkdir -p "$T/../build/Marathon/Assets/shaders"; cp "$T"/../Assets/shaders/marathon*.shader_c "$T/../build/Marathon/Assets/shaders/"; ls -l "$T/../build/Marathon"
