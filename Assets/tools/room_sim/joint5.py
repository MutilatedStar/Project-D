import math, collections
from sim import *
P=dict(radius=6.5,vmax=12.0,damp=3.5,half=0.45,dur=0.55,falloff=0.5,stop=1.2,gain=15.0,approach=5.0)
g,W,H=make(5,P)
crates=find(g,'C'); plates=find(g,'T'); start=find(g,'P')[0]
q=lambda p:(round(p[0]*4)/4,round(p[1]*4)/4)
reach=reachable(g,(int(start[0]),int(start[1])))
stands=[(cx+.5,cy+.5) for (cx,cy) in reach]
def on(c,pl): return abs(c[0]-pl[0])<0.4 and abs(c[1]-pl[1])<0.4

def bfs(c0,plate,limit=2500):
    seen={q(c0):None}; fr=collections.deque([q(c0)]); n=0
    while fr:
        s=fr.popleft(); n+=1
        if on(s,plate):
            path=[]; cur=s
            while seen[cur] is not None:
                prev,act=seen[cur]; path.append((prev,act,cur)); cur=prev
            return path[::-1]
        if n>limit: return None
        for st in stands:
            dd=math.hypot(st[0]-s[0],st[1]-s[1])
            if dd<0.9 or dd>=P['radius']: continue
            for pol in 'AR':
                e=q(pulse(g,s,st,pol,P))
                if e not in seen: seen[e]=(s,(st,pol)); fr.append(e)
    return None

A,B=crates[0],crates[1]
print("A start",A,"B start",B)
pa=bfs(A,plates[0])
print("A path pulses:",len(pa))
b=B
for prev,(st,pol),cur in pa:
    b2=q(pulse(g,b,st,pol,P))
    print(f"  pulse {pol} from {st}: A {prev}->{cur} | B {b}->{b2}")
    b=b2
print("B after A's solution:",b)
pb=bfs(b,plates[1])
print("B path from there:",None if pb is None else len(pb))
a=plates[0]; a=(plates[0][0]+0.0,plates[0][1]+0.0)
a=pa[-1][2]
if pb:
    for prev,(st,pol),cur in pb:
        a2=q(pulse(g,a,st,pol,P))
        print(f"  pulse {pol} from {st}: B {prev}->{cur} | A {a}->{a2} {'(A left plate!)' if not on(a2,plates[0]) else ''}")
        a=a2
    print("final A on plate:",on(a,plates[0]),"final B on plate:",on(pb[-1][2],plates[1]))
