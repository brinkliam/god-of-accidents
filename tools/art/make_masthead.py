"""The name of the village paper: only the letters it needs, out of Lobster Two Bold (SIL Open Font License).
A changed copy may not carry the reserved name "Lobster", so this one is called Thistlewick Masthead.
usage: make_masthead.py <LobsterTwo-Bold.ttf> <out.ttf>"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from fontTools import subset
from fontTools.ttLib import TTFont
src, out = sys.argv[1:3]
o = subset.Options(); o.layout_features = ['kern', 'liga']; o.name_IDs = [0, 1, 2, 3, 4, 5, 6, 13, 14]; o.hinting = False; o.notdef_outline = True
f = TTFont(src)
s = subset.Subsetter(o); s.populate(text='The Thistlewick Gazette'); s.subset(f)
for r in f['name'].names:
    new = {1: 'Thistlewick Masthead', 2: 'Bold', 3: 'ThistlewickMasthead-Bold', 4: 'Thistlewick Masthead Bold', 6: 'ThistlewickMasthead-Bold'}.get(r.nameID)
    if new: r.string = new
f.save(out)
print('saved', os.path.getsize(out), 'bytes', ''.join(sorted(map(chr, f.getBestCmap()))))
for r in f['name'].names: print(r.nameID, str(r)[:90].replace('\n', ' '))
