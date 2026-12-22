# shader.sh : compiles Assets/shaders/marathon.shader
T="$(cd "$(dirname "$0")" && pwd)"; cd "/c/Program Files (x86)/Steam/steamapps/common/sbox"; ./bin/managed/ShaderCompiler.exe -slang -only "${1:-marathon}" -assets "$(cygpath -w "$T/../Assets")" 2>&1 | grep -iE "error|fail|${1:-marathon}" | tail -12
