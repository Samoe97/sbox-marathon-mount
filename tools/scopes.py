# scopes.py <timeline.json> [least ms] : adds up a profiler timeline by scope, nested, with calls and own time
import json,sys,collections
t=open(sys.argv[1],encoding='utf-8',errors='replace').read(); d=json.loads(t[t.index('{'):])
k=[x for x in d if isinstance(d[x],list) and d[x] and 'SpanIndex' in d[x][0]][0]; s=d[k]
if len(sys.argv)>3: print(s[0])
by={x['SpanIndex']:x for x in s}; own=collections.Counter(); inc=collections.Counter(); n=collections.Counter(); kids=collections.Counter()
for x in s:
    p=x['Parent']
    if p in by: kids[p]+=x['DurationMs']
for x in s: own[x['Name']]+=x['SelfMs']; inc[x['Name']]+=x['DurationMs']; n[x['Name']]+=1
for name,v in own.most_common(28):
    if v>float(sys.argv[2] if len(sys.argv)>2 else 1): print(f'{v:8.1f} own {inc[name]:8.1f} all {n[name]:6} x {name}')
print({x:d[x] for x in d if x!=k and not isinstance(d[x],list)})
