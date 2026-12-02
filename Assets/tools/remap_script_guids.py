#!/usr/bin/env python3
"""
remap_script_guids.py  -  repairs "Missing (Mono Script)" components in scenes / prefabs whose script GUID no longer matches the script's .meta file.

WHY: in the Assets archive that was uploaded, a number of components in Puzzle.unity (player controller, FloorManager, SwordController, HazardTileFx...) point at
script GUIDs that NO .meta file in the project owns, while the scripts themselves (same class names) exist under Scripts/Project-D with different GUIDs. Unity shows
those as "Missing script". The scene also records the class it expected (m_EditorClassIdentifier), so the right script can be found by name.

WHAT IT DOES: for every MonoBehaviour in every .unity / .prefab / .asset whose m_Script guid is owned by NO .meta anywhere under Assets, it looks up the class name the file
recorded and, if exactly one .cs file in the project has that name, rewrites that one guid line to the .cs file's guid. Nothing else in the file is touched.

USAGE:   python3 remap_script_guids.py /path/to/YourProject/Assets            (dry run: only reports)
         python3 remap_script_guids.py /path/to/YourProject/Assets --apply    (writes the changes; close Unity first, and commit / back up first)

Only run --apply if "Polarity Shift > Check Open Scene" in YOUR copy of the project reports missing scripts. If your real project is fine, the archive was simply
exported with different .meta files and you do not need this.
"""
import os, re, sys, collections

def main():
    if len(sys.argv) < 2:
        print(__doc__); sys.exit(1)
    root = sys.argv[1]; apply = '--apply' in sys.argv

    owned = set(); by_class = collections.defaultdict(list)
    for d, _, files in os.walk(root):
        for f in files:
            if not f.endswith('.meta'): continue
            p = os.path.join(d, f)
            try: t = open(p, encoding='utf-8', errors='ignore').read()
            except OSError: continue
            m = re.search(r'^guid: ([0-9a-f]{32})', t, re.M)
            if not m: continue
            owned.add(m.group(1))
            if f.endswith('.cs.meta'): by_class[f[:-8]].append(m.group(1))

    total = 0; per = collections.Counter(); skipped = collections.Counter()
    for d, _, files in os.walk(root):
        for f in files:
            if not f.endswith(('.unity', '.prefab', '.asset')): continue
            p = os.path.join(d, f)
            try: text = open(p, encoding='utf-8', errors='ignore', newline='').read()
            except OSError: continue
            if 'm_Script' not in text: continue
            docs = re.split(r'(?m)^(?=--- !u!)', text); changed = False; out = []
            for doc in docs:
                if doc.startswith('--- !u!114 '):
                    sm = re.search(r'm_Script: \{fileID: \d+, guid: ([0-9a-f]{32}), type: \d\}', doc)
                    em = re.search(r'm_EditorClassIdentifier: (.*)', doc)
                    if sm and sm.group(1) not in owned and em:
                        cls = re.split(r'[.:]', em.group(1).strip().rstrip('\r'))[-1]
                        cand = by_class.get(cls, [])
                        if len(cand) == 1:
                            doc = doc.replace('guid: ' + sm.group(1), 'guid: ' + cand[0], 1)
                            changed = True; total += 1; per[cls] += 1
                        else:
                            skipped[(cls, len(cand))] += 1
                out.append(doc)
            if changed and apply:
                open(p, 'w', encoding='utf-8', newline='').write(''.join(out))
            if changed: print(('FIXED   ' if apply else 'WOULD FIX ') + os.path.relpath(p, root))

    print()
    print(('Rewrote' if apply else 'Would rewrite'), total, 'script reference(s):')
    for cls, n in per.most_common(): print(f'   {cls:32s} x{n}')
    if skipped:
        print('Left alone (class unknown, ambiguous, or a package script):')
        for (cls, n), c in skipped.most_common(12): print(f'   {cls or "(no class recorded)":32s} x{c}  ({n} matching .cs file(s))')
    if not apply: print('\nDry run only. Add --apply to write the changes.')

if __name__ == '__main__': main()
