import json,os
_m=json.load(open(os.path.join(os.path.dirname(__file__),'maps.json')))
NAMES={1:"Intake Bay",2:"Cable Run",3:"Pillar Hall",4:"Live Wire Junction",5:"Reactor Core"}
ROOMS={int(k):(NAMES[int(k)],v) for k,v in _m.items()}
def parse(txt):
    rows=txt.strip("\n").split("\n"); w=max(len(r) for r in rows)
    return [r.ljust(w) for r in rows]
