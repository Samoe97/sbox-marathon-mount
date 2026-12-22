# after an edit: wait for the hot compile, print errors or success
CLI="/c/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe"; L="/c/Program Files (x86)/Steam/steamapps/common/sbox/logs/sbox-dev.log"; sleep 4
for i in $(seq 1 12); do r=$(timeout 8 "$CLI" --call editor_status 2>&1); echo "$r" | grep -q '"IsCompiling": false' && break; sleep 1; done
echo "$r" | grep -E "LastCompile"; echo "$r" | grep -q 'Succeeded": true' || grep "Error |" "$L" | tail -12 | cut -c30-280
grep "Marathon: " "$L" | grep -v Error | tail -4 | cut -c12-170
