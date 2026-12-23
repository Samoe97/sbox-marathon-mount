# release.sh <version> : packs build/Marathon with the installer into release/marathon-mount-<version>.zip. Run build.sh first.
set -e; cd "$(dirname "$0")/.."; V="${1:?version, such as 1.0.0}"; mkdir -p release
for f in $(cd Assets/shaders; ls marathon*.shader_c); do cmp "Assets/shaders/$f" "build/Marathon/Assets/shaders/$f"; done
[ -z "$(find Code -name '*.cs' ! -path '*/obj/*' -newer build/Marathon/package.local.marathon.dll)" ] || { echo "Code is newer than the build: run build.sh first"; exit 1; }
python -I - "$V" <<'P'
import sys, zipfile, pathlib
name = f'marathon-mount-{sys.argv[1]}'
note = '''Marathon mount for s&box

You need s&box and Marathon, both installed through Steam.

1. Close s&box.
2. Double-click Install.bat.
3. Start Sandbox in s&box, open the spawn menu (Q) and choose Marathon.
   Maps are in the map picker.

Uninstall.bat takes it out again.
By hand: copy the Marathon folder into s&box's "mounts" folder.

Help, updates and source code: https://github.com/Samoe97/sbox-marathon-mount
Licence: GPL-3.0 or later (LICENSE.txt).
'''
crlf = lambda b: b.replace( b'\r\n', b'\n' ).replace( b'\n', b'\r\n' )
with zipfile.ZipFile( f'release/{name}.zip', 'w', zipfile.ZIP_DEFLATED, compresslevel=9 ) as z:
    z.writestr( f'{name}/README.txt', crlf( note.encode() ) )
    for file, to in ('Install.bat',)*2, ('Uninstall.bat',)*2, ('install.ps1',)*2, ('LICENSE', 'LICENSE.txt'), ('THIRD-PARTY-NOTICES.txt',)*2:
        z.writestr( f'{name}/{to}', crlf( pathlib.Path( file ).read_bytes() ) )
    for file in sorted( pathlib.Path( 'build/Marathon' ).rglob( '*' ) ):
        if file.is_file(): z.write( file, f'{name}/{file.relative_to( "build" ).as_posix()}' )
P
ls -l "release/marathon-mount-$V.zip"
