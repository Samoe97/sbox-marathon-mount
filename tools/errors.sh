# errors.sh : prints the compile errors of this project from the open editor
"/c/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe" --call compile_status | python -I -c "
import json,sys
for c in json.load(sys.stdin)['Compilers']:
    if c['Errors']:
        for d in c['Diagnostics']: print(c['Name'], json.dumps(d)[:420])
    elif 'marathon' in c['Name']: print(c['Name'], 'ok' if c['Success'] else 'failed')"
