import math, sys, itertools, collections
from rooms import ROOMS, parse

DT=0.02
def make(room, p):
    g=parse(ROOMS[room][1]); H=len(g); W=len(g[0])
    return g,W,H

def solid(g,cx,cy,door_closed=True):
    if cy<0 or cx<0 or cy>=len(g) or cx>=len(g[0]): return True
    c=g[cy][cx]
    if c in '#><^v1234': return True
    if c==' ': return True
    if c=='D' and door_closed: return True
    return False

def collide_axis(g,pos,half,axis,door_closed):
    # push pos out of any solid cell along axis; return (pos, hit)
    x,y=pos
    hit=False
    x0=int(math.floor(x-half)); x1=int(math.floor(x+half)); y0=int(math.floor(y-half)); y1=int(math.floor(y+half))
    for cy in range(y0,y1+1):
        for cx in range(x0,x1+1):
            if solid(g,cx,cy,door_closed):
                # overlap?
                if x+half>cx and x-half<cx+1 and y+half>cy and y-half<cy+1:
                    hit=True
                    if axis==0:
                        # push along x minimal
                        if x<cx+0.5: x=cx-half
                        else: x=cx+1+half
                    else:
                        if y<cy+0.5: y=cy-half
                        else: y=cy+1+half
    return (x,y),hit

def pulse(g,crate,player,polarity,P,door_closed=True):
    """One pulse, velocity-steering model (mirrors MagneticPulse.cs):
       desired velocity = away/toward the robot, speed falls off with distance; crate is steered to it with a P-controller force."""
    R=P['radius']; vmax=P['vmax']; c=P['damp']; half=P['half']; T=P['dur']
    fexp=P['falloff']; stop=P['stop']; gain=P['gain']; appr=P['approach']
    x,y=crate; vx=vy=0.0; t=0.0; steps=0
    while True:
        if t<T:
            dx=player[0]-x; dy=player[1]-y; d=math.hypot(dx,dy)
            if 0.05<d<R:
                k=(1-d/R)**fexp
                sp=vmax*k
                if polarity=='A':
                    sp=min(sp,appr*max(0.0,d-stop)); ux,uy=dx/d,dy/d
                else:
                    ux,uy=-dx/d,-dy/d
                vdx=ux*sp; vdy=uy*sp
                vx+=(vdx-vx)*min(1.0,gain*DT); vy+=(vdy-vy)*min(1.0,gain*DT)
        vx/=(1+c*DT); vy/=(1+c*DT)
        sp2=math.hypot(vx,vy)
        if sp2>vmax: vx*=vmax/sp2; vy*=vmax/sp2
        x+=vx*DT; (x,y),h=collide_axis(g,(x,y),half,0,door_closed)
        if h: vx=0
        y+=vy*DT; (x,y),h=collide_axis(g,(x,y),half,1,door_closed)
        if h: vy=0
        t+=DT; steps+=1
        if t>=T and math.hypot(vx,vy)<0.03: break
        if steps>600: break
    return (x,y)

def find(g,ch):
    out=[]
    for cy,row in enumerate(g):
        for cx,c in enumerate(row):
            if c==ch: out.append((cx+0.5,cy+0.5))
    return out

def walkable_cells(g,hazard_ok=False,door_closed=True):
    cells=[]
    for cy,row in enumerate(g):
        for cx,c in enumerate(row):
            if solid(g,cx,cy,door_closed): continue
            if c in 'Ee' and not hazard_ok: continue
            cells.append((cx,cy))
    return cells

def reachable(g,start,hazard_ok=False,door_closed=True):
    cells=set(walkable_cells(g,hazard_ok,door_closed))
    q=collections.deque([start]); seen={start}
    while q:
        cx,cy=q.popleft()
        for dx,dy in((1,0),(-1,0),(0,1),(0,-1)):
            n=(cx+dx,cy+dy)
            if n in cells and n not in seen: seen.add(n); q.append(n)
    return seen

def solve(room,P,ci=0,pi=0,verbose=True,max_states=3000):
    g,W,H=make(room,P)
    start=find(g,'P')[0]; crates=find(g,'C'); plates=find(g,'T')
    startcell=(int(start[0]),int(start[1]))
    reach=reachable(g,startcell)            # robot never enters E
    q=lambda p:(round(p[0]*4)/4,round(p[1]*4)/4)
    crate0=crates[ci]
    plate=plates[pi]
    def on_plate(c): return abs(c[0]-plate[0])<0.4 and abs(c[1]-plate[1])<0.4
    # BFS: state = crate pos (quantized). robot can walk anywhere in `reach` that isn't crate-overlapped
    # (robot reachability is recomputed ignoring crate; approximation: crate blocks nothing for the robot)
    seen={q(crate0):None}; frontier=collections.deque([q(crate0)]); depth={q(crate0):0}
    # Player stand points: cell centres plus half-cell offsets for finer aiming
    stands=[]
    for (cx,cy) in reach:
        for ox in (0.5,):
            for oy in (0.5,):
                stands.append((cx+ox,cy+oy))
    n=0
    while frontier:
        s=frontier.popleft(); n+=1
        if on_plate(s):
            path=[]; cur=s
            while seen[cur] is not None:
                prev,act=seen[cur]; path.append((prev,act,cur)); cur=prev
            return path[::-1],len(seen)
        if n>max_states: break
        for st in stands:
            dd=math.hypot(st[0]-s[0],st[1]-s[1])
            if dd<0.9 or dd>=P['radius']: continue   # robot can't stand inside the crate / out of range
            for pol in 'AR':
                e=pulse(g,s,st,pol,P)
                e=q(e)
                if e not in seen:
                    seen[e]=(s,(st,pol)); depth[e]=depth[s]+1; frontier.append(e)
    return None,len(seen)


if __name__=='__main__':
    import time
    P=dict(radius=6.5,vmax=12.0,damp=3.5,half=0.45,dur=0.55,falloff=0.5,stop=1.2,gain=15.0,approach=5.0)
    jobs=[(1,0,0),(2,0,0),(3,0,0),(4,0,0),(5,0,0),(5,1,1)]
    if len(sys.argv)>1: jobs=[j for j in jobs if str(j[0]) in sys.argv[1:]]
    for r,ci,pi in jobs:
        t=time.time()
        path,n=solve(r,P,ci,pi)
        print(f"ROOM {r} {ROOMS[r][0]} crate#{ci}->plate#{pi}: states={n} t={time.time()-t:.1f}s")
        if path is None: print("  NO SOLUTION in model"); continue
        print("  pulses:",len(path))
        for prev,(st,pol),cur in path:
            print(f"   crate ({prev[0]:.2f},{prev[1]:.2f}) --{'ATTRACT' if pol=='A' else 'REPEL '} robot@({st[0]:.1f},{st[1]:.1f})--> ({cur[0]:.2f},{cur[1]:.2f})")
