import re, os, glob, hashlib, json
from PIL import Image
PROJ='/home/claude/proj'; OUT='/home/claude/out/Assets'
SHEET_DIR=PROJ+'/Tile Palette/Project D/Pixel_Sci-Fi_Tileset_v1.0'
sheet_meta=open(SHEET_DIR+'/spritesheet.png.meta').read()
SHEET_GUID=re.search(r'^guid: ([0-9a-f]{32})',sheet_meta,re.M).group(1)
table=dict(re.findall(r'^\s+(spritesheet_\d+): (-?\d+)$',sheet_meta[sheet_meta.index('nameFileIdTable'):],re.M))
def sprite_ref(n): return '{fileID: %s, guid: %s, type: 3}' % (table['spritesheet_%d'%n], SHEET_GUID)
def guid_for(s): return hashlib.md5(('polarity-shift:'+s).encode()).hexdigest()

# ------------------------------------------------------------ 1. Tile assets (copy of the project's own tile format)
tile_tpl=open(SHEET_DIR+'/spritesheet_0.asset').read()
tile_meta_tpl=open(SHEET_DIR+'/spritesheet_0.asset.meta').read()
TILES={ # name -> (sprite number, collider type 0 none / 2 grid)
 'PS_Floor_A':(25,0),'PS_Floor_B':(26,0),'PS_Floor_C':(27,0),
 'PS_Wall_A':(0,2),'PS_Wall_B':(1,2),'PS_Wall_Edge':(20,2)}
tdir=OUT+'/Tile Palette/Project D/Polarity Shift'; os.makedirs(tdir,exist_ok=True)
TILE_GUID={}
for name,(spr,col) in TILES.items():
    t=tile_tpl
    t=re.sub(r'm_Name: .*','m_Name: '+name,t)
    t=re.sub(r'm_Sprite: \{.*\}','m_Sprite: '+sprite_ref(spr),t)
    t=re.sub(r'm_ColliderType: \d','m_ColliderType: %d'%col,t)
    open(f'{tdir}/{name}.asset','w',newline='\n').write(t)
    g=guid_for('tile:'+name); TILE_GUID[name]=g
    open(f'{tdir}/{name}.asset.meta','w',newline='\n').write(re.sub(r'guid: [0-9a-f]{32}','guid: '+g,tile_meta_tpl,count=1))
print('tile assets:',list(TILES))

# ------------------------------------------------------------ 2. PolarityTileSet asset
ts_guid=guid_for('PolarityTileSet')   # same guid the .cs.meta uses
cs_meta=OUT+'/Scripts/Polarity/PolarityTileSet.cs.meta'
open(cs_meta,'w',newline='\n').write("""fileFormatVersion: 2
guid: %s
MonoImporter:
  externalObjects: {}
  serializedVersion: 2
  defaultReferences: []
  executionOrder: 0
  icon: {instanceID: 0}
  userData: 
  assetBundleName: 
  assetBundleVersion: 
""" % ts_guid)
slots=[('floorA',25),('floorB',26),('floorC',27),('wallA',0),('wallB',1),('wallEdge',20),('crate',46),('plate',40),('doorClosed',36),('doorOpen',38),
       ('hatch',49),('core',48),('charger',68),('hazardStripes',12),('energyGrid',13),('spark',56),('trap',65)]
body=''.join('  %s: %s\n'%(k,sprite_ref(n)) for k,n in slots)
asset=f"""%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!114 &11400000
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: 0}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {ts_guid}, type: 3}}
  m_Name: PolarityTileSet
  m_EditorClassIdentifier: Assembly-CSharp::PolarityTileSet
{body}  itemLayerId: -1869315837
  wallLayerId: 714069359
"""
os.makedirs(OUT+'/Resources',exist_ok=True)
open(OUT+'/Resources/PolarityTileSet.asset','w',newline='\n').write(asset)
native_meta="""fileFormatVersion: 2
guid: %s
NativeFormatImporter:
  externalObjects: {}
  mainObjectFileID: 11400000
  userData: 
  assetBundleName: 
  assetBundleVersion: 
"""
open(OUT+'/Resources/PolarityTileSet.asset.meta','w',newline='\n').write(native_meta % guid_for('PolarityTileSet.asset'))
print('tile set asset written with',len(slots),'sprite slots')

# ------------------------------------------------------------ 3. thumbnails rendered from the palette
sheet=Image.open(SHEET_DIR+'/spritesheet.png').convert('RGBA')
def spr(n):
    r,c=divmod(n,10); return sheet.crop((c*16,r*16,c*16+16,r*16+16))
src=open(OUT+'/Scripts/Polarity/PolarityRoomLibrary.cs').read()
blocks=re.findall(r'Number = (\d+),\s*Name = "(.*?)",.*?Rows = new string\[\]\s*\{(.*?)\n\s*\}',src,re.S)
thumb_tpl=open(PROJ+'/Stages/Thumbnails/stage-3.png.meta').read()
os.makedirs(OUT+'/Stages/Thumbnails',exist_ok=True)
THUMB={}
def ids(n): return n
for num,name,rows in blocks:
    rows=re.findall(r'"(.*?)",',rows); H=len(rows); W=max(map(len,rows))
    solid=set('#><^v1234')
    at=lambda x,y: rows[y][x] if 0<=y<H and 0<=x<len(rows[y]) else '#'
    im=Image.new('RGBA',(W*16,H*16),(8,9,14,255))
    def put(n,x,y): s=spr(n); im.paste(s,(x*16,y*16),s)
    for y in range(H):
        for x in range(W):
            c=at(x,y)
            if c in '#><^v':
                exposed=any(at(x+dx,y+dy) not in solid for dx in(-1,0,1) for dy in(-1,0,1) if (dx,dy)!=(0,0))
                if exposed: put(20 if at(x,y-1) not in solid else 0,x,y)
                if c in '><^v' and exposed: put(65,x,y)
                continue
            h=(x*7+y*13)&7
            put(26 if h==0 else 27 if h==1 else 25,x,y)
            if c in '1234': put(0,x,y)
            if c=='E': put(12,x,y); put(56,x,y)
            elif c=='e': put(13,x,y); put(56,x,y)
            elif c=='T': put(40,x,y)
            elif c=='D': put(36,x,y)
            elif c=='K': put(48,x,y)
            elif c=='X': put(49,x,y)
            elif c=='S': put(68,x,y)
            elif c=='C': put(46,x,y)
    # fit into the same 384x256 frame the existing thumbnails use
    scale=min(384/im.size[0],256/im.size[1]); nw,nh=int(im.size[0]*scale),int(im.size[1]*scale)
    frame=Image.new('RGBA',(384,256),(10,11,18,255)); frame.paste(im.resize((nw,nh),Image.NEAREST),((384-nw)//2,(256-nh)//2))
    fn=f'polarity-{num}-{name.lower().replace(" ","-")}.png'
    frame.save(OUT+'/Stages/Thumbnails/'+fn)
    g=guid_for('thumb:'+fn); THUMB[int(num)]=g
    meta=re.sub(r'guid: [0-9a-f]{32}','guid: '+g,thumb_tpl,count=1)
    meta=re.sub(r'spriteID: [0-9a-f]{32}','spriteID: '+hashlib.md5(('sprite:'+g).encode()).hexdigest()[:16]+'0'*16,meta)
    open(OUT+'/Stages/Thumbnails/'+fn+'.meta','w',newline='\n').write(meta)
print('thumbnails:',len(THUMB))
json.dump(THUMB,open('/home/claude/scenetools/thumbs.json','w'))

# ------------------------------------------------------------ 4. Stage catalog (what Stage Select shows)
cat=open(PROJ+'/Resources/StageCatalog.asset').read()
head=cat[:cat.index('  stages:')]
ent=''
for num,name,rows in blocks:
    obj=re.search(r'Number = %s,.*?Objective = "(.*?)",'%num,src,re.S).group(1)
    ent+="  - id: %s\n    displayName: %s\n    mode: 0\n    order: %s\n    thumbnail: {fileID: 21300000, guid: %s, type: 3}\n    description: '%s'\n"%(name.lower().replace(' ','-'),name,num,THUMB[int(num)],obj)
os.makedirs(OUT+'/Resources',exist_ok=True)
open(OUT+'/Resources/StageCatalog.asset','w',newline='\n').write(head+'  stages:\n'+ent)
print('catalog written:',len(blocks),'rooms')
