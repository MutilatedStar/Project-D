import re, collections
DOC = re.compile(r'--- !u!(\d+) &(\d+)( stripped)?')
class Scene:
    def __init__(self, path):
        self.path = path
        txt = open(path, encoding='utf-8', newline='').read()
        self.nl = '\r\n' if '\r\n' in txt else '\n'
        parts = re.split(r'(?m)^(?=--- !u!)', txt)
        self.head = parts[0]
        self.docs = collections.OrderedDict()   # fid -> [cid, text, stripped]
        for d in parts[1:]:
            m = DOC.match(d)
            self.docs[m.group(2)] = [m.group(1), d, bool(m.group(3))]
    def text(self):
        return self.head + ''.join(v[1] for v in self.docs.values())
    def save(self, path=None):
        open(path or self.path, 'w', encoding='utf-8', newline='').write(self.text())
    def cls(self, fid): return self.docs[fid][0]
    def body(self, fid): return self.docs[fid][1]
    def name(self, fid):
        m = re.search(r'm_Name: (.*)', self.docs[fid][1]); return m.group(1).strip() if m else None
    def go_of(self, fid):
        m = re.search(r'm_GameObject: \{fileID: (\d+)\}', self.docs[fid][1]); return m.group(1) if m else None
    def components(self, gofid):
        out = []
        for m in re.finditer(r'- component: \{fileID: (\d+)\}', self.docs[gofid][1]): out.append(m.group(1))
        return out
    def transform_of(self, gofid):
        for c in self.components(gofid):
            if c in self.docs and self.docs[c][0] in ('4', '224'): return c
        return None
    def father(self, tf):
        m = re.search(r'm_Father: \{fileID: (\d+)\}', self.docs[tf][1]); return m.group(1) if m else '0'
    def children(self, tf):
        d = self.docs[tf][1]
        m = re.search(r'm_Children:(.*?)\n  m_', d, re.S)
        return re.findall(r'\{fileID: (\d+)\}', m.group(1)) if m else []
    def scene_roots(self):
        for fid, (c, d, s) in self.docs.items():
            if c == '1660057539':
                return fid, re.findall(r'\{fileID: (\d+)\}', d)
        return None, []
    def script_guid(self, fid):
        m = re.search(r'm_Script: \{fileID: \d+, guid: ([0-9a-f]{32})', self.docs[fid][1]); return m.group(1) if m else None
    def subtree(self, gofid):
        """GameObject ids + all their component ids in the subtree rooted at gofid."""
        gos = [gofid]; tf = self.transform_of(gofid)
        for ch in self.children(tf):
            gos += self.subtree(self.go_of(ch))
        return gos
    def doc_ids_for(self, gofids):
        ids = []
        for g in gofids:
            ids.append(g); ids += [c for c in self.components(g) if c in self.docs]
        return ids
