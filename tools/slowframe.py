# slowframe.py [from ms] [to ms] [count] : what the slowest frames of the last profiler capture between those times were spent on, scope by scope
import json,subprocess,sys
CLI=r"C:/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe"
def call(n,a):
    t=subprocess.run([CLI,"--call",n,json.dumps(a)],capture_output=True,encoding="utf-8",errors="replace").stdout; return json.loads(t[t.index('{'):])
lo,hi,n=(float(sys.argv[i]) if len(sys.argv)>i else v for i,v in ((1,0),(2,1e9),(3,2)))
f=[x for x in call("profiler_frames",{"limit":1000,"order":"time"})["Frames"] if lo<=x["StartMs"]<=hi]
print(len(f),"frames; slow ones at",[(round(x["StartMs"]),round(x["DurationMs"])) for x in f if x["DurationMs"]>30][:40])
for x in sorted(f,key=lambda x:-x["DurationMs"])[:int(n)]:
    a=x["StartMs"]; s=call("profiler_timeline",{"startMs":a,"endMs":a+x["DurationMs"],"minMs":1.2,"limit":3000}); s=next(v for v in s.values() if isinstance(v,list) and v and 'SpanIndex' in v[0])
    print(f"--- {x['DurationMs']:.0f} ms at {a:.0f}")
    for y in sorted(s,key=lambda y:(y["ThreadKey"],y["StartMs"])):
        if (y["SelfMs"] or 0)>1.2: print(f"  thread {y['ThreadKey']:<11} +{y['StartMs']-a:6.1f} {y['SelfMs']:6.1f} own {y['DurationMs']:6.1f}  {y['Name']}")
