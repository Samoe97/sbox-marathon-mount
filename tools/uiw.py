import struct, sys
POOLS=(0x80804F49,0x80804F52,0x80804F51,0x80804F50,0x80804F4F,0x80804F4E,0x80804F4C,0x80804F47,0x80804F43)
def arrays(d):
    out=[]
    for o in range(0,len(d)-16,4):
        if struct.unpack_from("<I",d,o)[0]==0x8080BFCD:
            n=struct.unpack_from("<Q",d,o+4)[0]; cls=struct.unpack_from("<I",d,o+12)[0]
            if 0<n<100000: out.append((o+16,n,cls))
    return out
def field(d,off):
    n=struct.unpack_from("<Q",d,off)[0]; r=struct.unpack_from("<Q",d,off+8)[0]
    return n, off+8+r+16
def decode(tag):
    d=open(f"raw/{tag}.bin","rb").read()
    AR=arrays(d)
    pools=sorted([(o,n,c) for o,n,c in AR if c in POOLS])
    def val(t):
        best=None
        for o,n,c in pools:
            if o<=t: best=(o,n,c)
        if best is None: return f"?{t:X}"
        o,n,c=best; k=c&0xFFFF
        if k==0x4F50: return f"{struct.unpack_from('<f',d,t)[0]:.6g}"
        if k==0x4F49: return f"b{d[t]}"
        if k==0x4F52: return f"i{struct.unpack_from('<I',d,t)[0]}"
        if k==0x4F4C: return f"T{struct.unpack_from('<I',d,t)[0]:08X}"
        if k==0x4F4E: return f"h{struct.unpack_from('<I',d,t)[0]:08X}"
        if k==0x4F4F: return "rgba("+",".join(f"{x:.3f}" for x in struct.unpack_from('<4f',d,t))+")"
        if k==0x4F51: return f"q{d[t:t+8].hex()}"
        return f"{k:04X}:{d[t:t+8].hex()}"
    nn,no=field(d,0x18)      # node names
    nt_n,nt_o=field(d,0x38)  # node types
    names=[struct.unpack_from("<I",d,no+4*i)[0] for i in range(nn)]
    types=[struct.unpack_from("<I",d,nt_o+16*i)[0] for i in range(nt_n)]
    fa1n,fa1o=field(d,0x48) if False else (None,None)
    inputs=[a for a in AR if a[2]==0x8080538B]
    # FA1: per-node input lists, find array
    fa1=[a for a in AR if a[2]==0x80804FA1]
    nodes={}
    if fa1:
        o,n,c=fa1[0]
        ins=[x for x in inputs if x[0]>o][:n]
        for i in range(n):
            node=struct.unpack_from("<I",d,o+24*i+4)[0]-1
            io,cnt,_=ins[i]
            recs=[]
            for j in range(cnt):
                e=io+24*j
                key=struct.unpack_from("<I",d,e+12)[0]; bb=struct.unpack_from("<I",d,e+20)[0]
                recs.append((key,val(e+20+bb)))
            nodes[node]=recs
    conns=[]
    fa5=[a for a in AR if a[2]==0x80804FA5]
    if fa5:
        o,n,c=fa5[0]
        for i in range(n):
            w=struct.unpack_from("<14I",d,o+56*i)
            conns.append((w[1]&0xFFFF,w[5],w[7]&0xFFFF,w[11]))
    return d,names,types,nodes,conns
if __name__=="__main__":
    for tag in sys.argv[1:]:
        d,names,types,nodes,conns=decode(tag)
        print(f"=== {tag} nodes {len(types)}")
        for i,t in enumerate(types):
            ins=" ".join(f"{k:X}={v}" for k,v in nodes.get(i,[]))
            print(f"  n{i:2} {names[i]:08X} type {t:08X} {ins}")
        print("  conns:", " ".join(f"{a}.{p:X}->{b}.{q:X}" for a,p,b,q in conns))
