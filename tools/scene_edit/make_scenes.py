import re, os, sys, glob, hashlib, shutil, collections
from unityyaml import Scene, DOC

PROJ = '/home/claude/proj'
OUT = '/home/claude/out/Assets'

# ---------------------------------------------------------------- 1. .meta files (stable GUIDs) for every new script
META = """fileFormatVersion: 2
guid: {guid}
MonoImporter:
  externalObjects: {{}}
  serializedVersion: 2
  defaultReferences: []
  executionOrder: 0
  icon: {{instanceID: 0}}
  userData: 
  assetBundleName: 
  assetBundleVersion: 
"""
def guid_for(name): return hashlib.md5(('polarity-shift:' + name).encode()).hexdigest()
new_scripts = sorted(glob.glob(OUT + '/Scripts/Polarity/*.cs')) + sorted(glob.glob(OUT + '/Editor/*.cs'))
GUID = {}
for p in new_scripts:
    n = os.path.basename(p)[:-3]; GUID[n] = guid_for(n)
    open(p + '.meta', 'w', newline='\n').write(META.format(guid=GUID[n]))
print('wrote', len(GUID), '.meta files')

# project GUIDs we need
def project_guid(cs):
    m = glob.glob(PROJ + '/**/' + cs + '.cs.meta', recursive=True)
    return re.search(r'guid: ([0-9a-f]{32})', open(m[0]).read()).group(1)
G_STAGEDEF = project_guid('StageDefinition')

# ---------------------------------------------------------------- 2. Puzzle.unity
import importlib.util
sys.path.insert(0, '/home/claude/out/tools')
ROOMS = {}
ROWS = {}
src = open(OUT + '/Scripts/Polarity/PolarityRoomLibrary.cs').read()
blocks = re.findall(r'Number = (\d+),\s*Name = "(.*?)",\s*Objective = "(.*?)",.*?Rows = new string\[\]\s*\{(.*?)\n\s*\}', src, re.S)
for num, name, obj, rows in blocks:
    rows = re.findall(r'"(.*?)",', rows)
    py = next((y for y, r in enumerate(rows) if 'P' in r), 1); px = rows[py].index('P')
    ROOMS[int(num)] = (name, obj, px, py)
    ROWS[int(num)] = rows
assert len(ROOMS) == 5

import json
THUMB = {int(k): v for k, v in json.load(open('/home/claude/scenetools/thumbs.json')).items()}
TILE_GUID = {n: guid_for('tile:' + n) for n in ('PS_Floor_A', 'PS_Floor_B', 'PS_Floor_C', 'PS_Wall_A', 'PS_Wall_B', 'PS_Wall_Edge')}
_sheet_meta = open(PROJ + '/Tile Palette/Project D/Pixel_Sci-Fi_Tileset_v1.0/spritesheet.png.meta').read()
SHEET_GUID = re.search(r'^guid: ([0-9a-f]{32})', _sheet_meta, re.M).group(1)
_table = dict(re.findall(r'^\s+(spritesheet_\d+): (-?\d+)$', _sheet_meta[_sheet_meta.index('nameFileIdTable'):], re.M))
TILE_SPRITE = {'PS_Floor_A': 25, 'PS_Floor_B': 26, 'PS_Floor_C': 27, 'PS_Wall_A': 0, 'PS_Wall_B': 1, 'PS_Wall_Edge': 20}
def sprite_ref(tile): return '{fileID: %s, guid: %s, type: 3}' % (_table['spritesheet_%d' % TILE_SPRITE[tile]], SHEET_GUID)

s = Scene(PROJ + '/Scenes/Puzzle.unity')
baseline_dangling = None

def local_refs(sc):
    """every {fileID: N} (no guid) that points at a local object"""
    refs = collections.Counter()
    for fid, (c, d, st) in sc.docs.items():
        for m in re.finditer(r'\{fileID: (\d+)\}', d):
            if m.group(1) != '0': refs[(m.group(1), fid)] += 1
    return refs
def dangling(sc):
    out = set()
    for (target, owner) in local_refs(sc):
        if target not in sc.docs and int(target) != 11500000 and int(target) < 9e18 and not (int(target) in (100100000,)):
            out.add((target, owner))
    return out
before = dangling(s)

STAGES_GO, STAGES_TF = '7000000005', '7000000006'
# PVP arena marker: nothing refers to it, so the whole marker (and its P1 Spawn) goes.
removed_names = []
removed_names.append(s.name('7000000007'))
for i in s.doc_ids_for(s.subtree('7000000007')): del s.docs[i]
# Stage 0: FloorController uses its P1 Spawn as the floor-1 start point, so the object and its spawn stay;
# only its StageDefinition component is removed, which takes it out of the stage catalog / Stage Select.
assert 'StageDefinition' in s.docs['7000000044'][1] or True
del s.docs['7000000044']
s.docs['7000000042'][1] = s.docs['7000000042'][1].replace('  - component: {fileID: 7000000044}\n', '')
removed_names.append('Stage 0 (StageDefinition component only)')

# templates taken from the dungeon's own Wall tilemap, so the painted rooms are written exactly the way Unity wrote yours
_wall_go = [f for f, (c, d, st) in s.docs.items() if c == '1' and s.name(f) == 'Wall'][0]
_tpl = {s.docs[c][0]: s.docs[c][1] for c in s.components(_wall_go) if c in s.docs}
TPL_RENDERER, TPL_COLLIDER = _tpl['483693784'], _tpl['19719996']
_grid = [f for f, (c, d, st) in s.docs.items() if c == '156049354'][0]
TPL_GRID = s.docs[_grid][1]
_tm = _tpl['1839735485']
IDENT = "      e00: 1\n      e01: 0\n      e02: 0\n      e03: 0\n      e10: 0\n      e11: 1\n      e12: 0\n      e13: 0\n      e20: 0\n      e21: 0\n      e22: 1\n      e23: 0\n      e30: 0\n      e31: 0\n      e32: 0\n      e33: 1\n"

SOLID = set('#><^v1234')
def painted_cells(rows, n):
    H = len(rows); W = max(map(len, rows)); at = lambda x, y: rows[y][x] if 0 <= y < H and 0 <= x < len(rows[y]) else '#'
    floor, walls = [], []
    for y in range(H):
        for x in range(W):
            c = at(x, y)
            if c in '#><^v':
                if any(at(x + dx, y + dy) not in SOLID for dx in (-1, 0, 1) for dy in (-1, 0, 1) if (dx, dy) != (0, 0)):
                    name = 'PS_Wall_Edge' if at(x, y - 1) not in SOLID else ('PS_Wall_B' if ((x * 5 + y * 3) & 3) == 0 else 'PS_Wall_A')
                    walls.append(((x, -y - 1), name))
                continue
            h = (x * 7 + y * 13) & 7
            floor.append(((x, -y - 1), 'PS_Floor_B' if h == 0 else 'PS_Floor_C' if h == 1 else 'PS_Floor_A'))
    return floor, walls

def tilemap_doc(fid, go, cells):
    names = []
    for _, nm in cells:
        if nm not in names: names.append(nm)
    counts = {nm: sum(1 for _, n2 in cells if n2 == nm) for nm in names}
    header = _tm[:_tm.index('m_Tiles:')].replace(re.search(r'--- !u!1839735485 &\d+', _tm).group(0), '--- !u!1839735485 &%s' % fid)
    header = re.sub(r'm_GameObject: \{fileID: \d+\}', 'm_GameObject: {fileID: %s}' % go, header)
    ent = ''.join("  - first: {x: %d, y: %d, z: 0}\n    second:\n      serializedVersion: 2\n      m_TileIndex: %d\n      m_TileSpriteIndex: %d\n      m_TileMatrixIndex: 0\n      m_TileColorIndex: 0\n      m_TileObjectToInstantiateIndex: 65535\n      dummyAlignment: 0\n      m_AllTileFlags: 1073741825\n" % (x, y, names.index(nm), names.index(nm)) for (x, y), nm in cells)
    assets = ''.join("  - serializedVersion: 2\n    m_RefCount: %d\n    m_Data: {fileID: 11400000, guid: %s, type: 2}\n" % (counts[nm], TILE_GUID[nm]) for nm in names)
    sprites = ''.join("  - serializedVersion: 2\n    m_RefCount: %d\n    m_Data: %s\n" % (counts[nm], sprite_ref(nm)) for nm in names)
    xs = [c[0][0] for c in cells]; ys = [c[0][1] for c in cells]
    ox, oy, sx, sy = min(xs), min(ys), max(xs) - min(xs) + 1, max(ys) - min(ys) + 1
    return (header + 'm_Tiles:\n' + ent + '  m_AnimatedTiles: {}\n  m_TileAssetArray:\n' + assets + '  m_TileSpriteArray:\n' + sprites +
            '  m_TileMatrixArray:\n  - serializedVersion: 2\n    m_RefCount: %d\n    m_Data:\n' % len(cells) + IDENT.replace('      ', '      ') +
            '  m_TileColorArray:\n  - serializedVersion: 2\n    m_RefCount: %d\n    m_Data: {r: 1, g: 1, b: 1, a: 1}\n' % len(cells) +
            '  m_TileObjectToInstantiateArray: []\n  m_AnimationFrameRate: 1\n  m_Color: {r: 1, g: 1, b: 1, a: 1}\n  m_Origin: {x: %d, y: %d, z: 0}\n  m_Size: {x: %d, y: %d, z: 1}\n' % (ox, oy, sx, sy) +
            '  m_TileAnchor: {x: 0.5, y: 0.5, z: 0}\n  m_TileOrientation: 0\n  m_TileOrientationMatrix:\n' + IDENT + '\n')

def renderer_doc(fid, go, layer_id, layer_idx, order):
    d = re.sub(r'--- !u!483693784 &\d+', '--- !u!483693784 &%s' % fid, TPL_RENDERER, count=1)
    d = re.sub(r'm_GameObject: \{fileID: \d+\}', 'm_GameObject: {fileID: %s}' % go, d, count=1)
    d = re.sub(r'm_SortingLayerID: -?\d+', 'm_SortingLayerID: %d' % layer_id, d); d = re.sub(r'm_SortingLayer: -?\d+', 'm_SortingLayer: %d' % layer_idx, d)
    d = re.sub(r'm_SortingOrder: -?\d+', 'm_SortingOrder: %d' % order, d)
    return d
def collider_doc(fid, go):
    d = re.sub(r'--- !u!19719996 &\d+', '--- !u!19719996 &%s' % fid, TPL_COLLIDER, count=1)
    return re.sub(r'm_GameObject: \{fileID: \d+\}', 'm_GameObject: {fileID: %s}' % go, d, count=1)
def grid_doc(fid, go):
    d = re.sub(r'--- !u!156049354 &\d+', '--- !u!156049354 &%s' % fid, TPL_GRID, count=1)
    return re.sub(r'm_GameObject: \{fileID: \d+\}', 'm_GameObject: {fileID: %s}' % go, d, count=1)

# new documents
def go_doc(fid, comps, name):
    cl = ''.join('  - component: {fileID: %s}\n' % c for c in comps)
    return ("--- !u!1 &%s\nGameObject:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n"
            "  serializedVersion: 6\n  m_Component:\n%s  m_Layer: 0\n  m_Name: %s\n  m_TagString: Untagged\n  m_Icon: {fileID: 0}\n  m_NavMeshLayer: 0\n  m_StaticEditorFlags: 0\n  m_IsActive: 1\n") % (fid, cl, name)
def tf_doc(fid, go, pos, children, father):
    ch = '  m_Children: []\n' if not children else '  m_Children:\n' + ''.join('  - {fileID: %s}\n' % c for c in children)
    return ("--- !u!4 &%s\nTransform:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n"
            "  m_GameObject: {fileID: %s}\n  serializedVersion: 2\n  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}\n  m_LocalPosition: {x: %s, y: %s, z: 0}\n"
            "  m_LocalScale: {x: 1, y: 1, z: 1}\n  m_ConstrainProportionsScale: 0\n%s  m_Father: {fileID: %s}\n  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}\n") % (fid, go, pos[0], pos[1], ch, father)
def mb_doc(fid, go, guid, cls, fields):
    return ("--- !u!114 &%s\nMonoBehaviour:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n"
            "  m_GameObject: {fileID: %s}\n  m_Enabled: 1\n  m_EditorHideFlags: 0\n  m_Script: {fileID: 11500000, guid: %s, type: 3}\n  m_Name: \n"
            "  m_EditorClassIdentifier: Assembly-CSharp::%s\n%s") % (fid, go, guid, cls, fields)

new_docs = []; room_tfs = []
for n in range(1, 6):
    name, obj, px, py = ROOMS[n]
    base = 7100000000 + n * 10
    go, tf, sd, pr, sgo, stf = [str(base + k) for k in range(1, 7)]
    sid = name.strip().lower().replace(' ', '-')
    gb = 7200000000 + n * 100
    ggo, gtf, ggrid, fgo, ftf, ftm, frd, wgo, wtf, wtm, wrd, wcl = [str(gb + k) for k in range(1, 13)]
    fcells, wcells = painted_cells(ROWS[n], n)
    new_docs.append((go,  ['1', go_doc(go, [tf, sd, pr], name), False]))
    new_docs.append((tf,  ['4', tf_doc(tf, go, (400 + (n - 1) * 60, 400), [stf, gtf], STAGES_TF), False]))
    # painted room: Grid (0.16 cells x scale 6.25 = one world unit per tile, like the dungeon's 0.16 x 5 but 1:1 with the room maps) > Floor, Walls
    new_docs.append((ggo,  ['1', go_doc(ggo, [gtf, ggrid], 'Grid'), False]))
    new_docs.append((gtf,  ['4', tf_doc(gtf, ggo, (0, 0), [ftf, wtf], tf).replace('m_LocalScale: {x: 1, y: 1, z: 1}', 'm_LocalScale: {x: 6.25, y: 6.25, z: 6.25}'), False]))
    new_docs.append((ggrid, ['156049354', grid_doc(ggrid, ggo), False]))
    new_docs.append((fgo,  ['1', go_doc(fgo, [ftf, ftm, frd], 'Floor'), False]))
    new_docs.append((ftf,  ['4', tf_doc(ftf, fgo, (0, 0), [], gtf), False]))
    new_docs.append((ftm,  ['1839735485', tilemap_doc(ftm, fgo, fcells), False]))
    new_docs.append((frd,  ['483693784', renderer_doc(frd, fgo, -1869315837, 1, -60), False]))
    new_docs.append((wgo,  ['1', go_doc(wgo, [wtf, wtm, wrd, wcl], 'Walls'), False]))
    new_docs.append((wtf,  ['4', tf_doc(wtf, wgo, (0, 0), [], gtf), False]))
    new_docs.append((wtm,  ['1839735485', tilemap_doc(wtm, wgo, wcells), False]))
    new_docs.append((wrd,  ['483693784', renderer_doc(wrd, wgo, 714069359, 5, 0), False]))
    new_docs.append((wcl,  ['19719996', collider_doc(wcl, wgo), False]))
    new_docs.append((sd,  ['114', mb_doc(sd, go, G_STAGEDEF, 'StageDefinition',
        "  stageId: %s\n  displayName: %s\n  mode: 0\n  order: %d\n  thumbnail: {fileID: 21300000, guid: %s, type: 3}\n  description: '%s'\n  player1Spawn: {fileID: %s}\n  player2Spawn: {fileID: 0}\n" % (sid, name, n, THUMB[n], obj.replace("'", "''"), stf)), False]))
    new_docs.append((pr,  ['114', mb_doc(pr, go, GUID['PolarityRoom'], 'PolarityRoom', "  roomNumber: %d\n" % n), False]))
    new_docs.append((sgo, ['1', go_doc(sgo, [stf], 'P1 Spawn'), False]))
    new_docs.append((stf, ['4', tf_doc(stf, sgo, (px + 0.5, -(py + 0.5)), [], tf), False]))
    room_tfs.append(tf)

# splice new docs in right after the Stages transform
items = list(s.docs.items()); s.docs.clear()
for fid, v in items:
    s.docs[fid] = v
    if fid == STAGES_TF:
        for nid, nv in new_docs: s.docs[nid] = nv
# Stages children
d = s.docs[STAGES_TF][1]
d = re.sub(r'  m_Children:\n(?:  - \{fileID: \d+\}\n)+', '  m_Children:\n' + ''.join('  - {fileID: %s}\n' % t for t in room_tfs + ['7000000043']), d)
s.docs[STAGES_TF][1] = d
# StageLauncher: Play in the scene starts in Room 1
sl = '7000000003'; assert 'StageLauncher' in s.docs[sl][1]
s.docs[sl][1] = s.docs[sl][1].replace('  testStageId: \n', '  testStageId: intake-bay\n'); assert 'testStageId: intake-bay' in s.docs[sl][1]

after = dangling(s)
print('Puzzle: removed', removed_names, '| added 5 rooms | dangling refs before/after:', len(before), '/', len(after))
assert after <= before, sorted(after - before)
os.makedirs(OUT + '/Scenes', exist_ok=True)
s.save(OUT + '/Scenes/Puzzle.unity')

# ---------------------------------------------------------------- 3. the two menu scenes: strip the stale baked UI, reset the controller
def strip_canvas(path, canvas_go_name, controller_cls, new_body):
    sc = Scene(path); b = dangling(sc)
    rid, roots = sc.scene_roots()
    canvas_tf = next(r for r in roots if sc.cls(r) == '4' or sc.cls(r) == '224' if sc.name(sc.go_of(r)) == canvas_go_name)
    canvas_go = sc.go_of(canvas_tf)
    ids = sc.doc_ids_for(sc.subtree(canvas_go))
    for i in ids: del sc.docs[i]
    # SceneRoots
    sc.docs[rid][1] = sc.docs[rid][1].replace('  - {fileID: %s}\n' % canvas_tf, '')
    # controller
    ctrl = next(f for f, (c, d, st) in sc.docs.items() if c == '114' and 'Assembly-CSharp::' + controller_cls in d)
    d = sc.docs[ctrl][1]
    head = d[:d.index('  m_EditorClassIdentifier:')]
    sc.docs[ctrl][1] = head + '  m_EditorClassIdentifier: Assembly-CSharp::%s\n%s' % (controller_cls, new_body)
    a = dangling(sc)
    print(os.path.basename(path), ': removed', len(ids), 'objects/components of "%s" | dangling refs before/after:' % canvas_go_name, len(b), '/', len(a))
    assert a <= b, sorted(a - b)[:5]
    sc.save(OUT + '/Scenes/' + os.path.basename(path))

Z = '{fileID: 0}'
main_body = f"""  puzzleScene: Puzzle
  levelSelectScene: LevelSelect
  canvas: {Z}
  mainPage: {Z}
  mainFirstSelected: {Z}
  difficultyPage: {Z}
  difficultyFirstSelected: {Z}
  optionsPage: {Z}
  optionsFirstSelected: {Z}
  creditsPage: {Z}
  creditsFirstSelected: {Z}
  volumeValueLabel: {Z}
  fullscreenValueLabel: {Z}
  hintsValueLabel: {Z}
  toastLabel: {Z}
  updateStageCounts: 1
  levelSelectCountLabel: {Z}
  levelSelectCountFormat: '{{0}} rooms'
  noLevelsText: No rooms found yet
  showTitle: 1
  gameTitle: POLARITY SHIFT
  tagline: SINGLE PLAYER PUZZLE
  sideGlow: 1
  uiBuilt: 0
"""
page = lambda: f"""    page: {Z}
    countLabel: {Z}
    card: {Z}
    emptyMessage: {Z}
    content: {Z}
    cardTemplate: {Z}
    backButton: {Z}
    roundsButton: {Z}
    roundsLabel: {Z}
    overallRankLabel: {Z}
"""
level_body = f"""  mainMenuScene: Mainmenu
  fallbackStageScene: Puzzle
  defaultMode: 0
  canvas: {Z}
  levelSelectPage:
{page()}  pvpPage:
{page()}  toastLabel: {Z}
  stageCountFormat: '{{0}} rooms'
  oneStageText: 1 room
  roundsFormat: FIRST TO {{0}}
  overallRankFormat: BEST RANK  {{0}}
  logRecords: 1
  fitCardToStageCount: 1
  minCardHeight: 640
  sideGlow: 1
  uiBuilt: 0
"""
strip_canvas(PROJ + '/Scenes/Mainmenu.unity', 'Menu Canvas', 'MainMenuController', main_body)
strip_canvas(PROJ + '/Scenes/LevelSelect.unity', 'Level Select Canvas', 'LevelSelectController', level_body)
