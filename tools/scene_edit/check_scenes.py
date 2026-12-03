import re,sys,collections
sys.path.insert(0,'/home/claude/scenetools')
from unityyaml import Scene
def check(path,label):
    s=Scene(path); problems=[]
    # hierarchy symmetry
    tfs={f for f,(c,d,st) in s.docs.items() if c in('4','224') and not st}
    for f in tfs:
        for ch in s.children(f):
            if ch in s.docs and s.docs[ch][0] in('4','224') and s.father(ch)!=f: problems.append(f"child {ch} of {f} has father {s.father(ch)}")
        fa=s.father(f)
        if fa!='0' and fa in tfs and f not in s.children(fa): problems.append(f"transform {f} names father {fa} but is not in its children")
    # GameObject <-> component symmetry
    for f,(c,d,st) in s.docs.items():
        if c=='1' and not st:
            for comp in s.components(f):
                if comp not in s.docs: problems.append(f"GO {f} lists missing component {comp}")
                elif s.go_of(comp)!=f: problems.append(f"component {comp} listed by GO {f} but owned by {s.go_of(comp)}")
        elif c not in('1','1660057539','1001','29','104','157','196','1102','1101','850595691','43','48','21','1','23','2','3','13','1045','1032') and s.go_of(f) and s.go_of(f) not in s.docs:
            problems.append(f"doc {f} (class {c}) belongs to missing GameObject {s.go_of(f)}")
    rid,roots=s.scene_roots()
    for r in roots:
        if r not in s.docs: problems.append(f"SceneRoots lists missing {r}")
    # every top-level transform should be in SceneRoots
    for f in tfs:
        if s.father(f)=='0' and f not in roots: problems.append(f"root transform {f} not in SceneRoots")
    # duplicates are impossible in an OrderedDict, but check header ids vs keys
    print(f"{label}: {len(s.docs)} docs, {len(tfs)} transforms -> {'OK' if not problems else str(len(problems))+' PROBLEMS'}")
    for p in problems[:8]: print("   ",p)
    return problems
import os
ok=True
for n in ['Puzzle','Mainmenu','LevelSelect']:
    a=check(f'/home/claude/proj/Scenes/{n}.unity',n+' (original)')
    b=check(f'/home/claude/out/Assets/Scenes/{n}.unity',n+' (edited)')
    ok &= len(b)<=len(a)
print("EDITED SCENES NO WORSE THAN ORIGINALS" if ok else "REGRESSION")
