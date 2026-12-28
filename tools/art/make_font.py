"""Fredoka (SIL Open Font License): the variable web font -> one TrueType file of one weight that Unity can read.

    python make_font.py fredoka-latin-wght.woff2 Fredoka-Bold.ttf 650 Bold
    python make_font.py fredoka-latin-wght.woff2 Fredoka-Medium.ttf 480 Medium
"""
import os
import sys
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

src, out, weight, name = (sys.argv[1:] + ['650', 'Bold'])[:4] if len(sys.argv) < 5 else sys.argv[1:5]
f = TTFont(src)
print('axes', [(a.axisTag, a.minValue, a.defaultValue, a.maxValue) for a in f['fvar'].axes], 'glyphs', len(f.getGlyphOrder()))
f = instancer.instantiateVariableFont(f, {a.axisTag: (float(weight) if a.axisTag == 'wght' else a.defaultValue) for a in f['fvar'].axes})
f.flavor = None
for r in f['name'].names:
    if r.nameID in (1, 16): r.string = 'Fredoka'
    if r.nameID in (2, 17): r.string = name
    if r.nameID == 3: r.string = f'Fredoka-{name};wght{weight}'
    if r.nameID == 4: r.string = f'Fredoka {name}'
    if r.nameID == 6: r.string = f'Fredoka-{name}'
    if r.nameID in (1, 3, 4, 6, 16): print(r.nameID, r.toUnicode())
cm = f.getBestCmap()


def free_the_space(font, space):
    """Pairs such as "space V" pull the V so close that the gap is gone at small sizes: the space is a space next to every letter."""
    dropped = 0
    for lookup in font['GPOS'].table.LookupList.Lookup:
        for sub in lookup.SubTable:
            sub = sub.ExtSubTable if sub.LookupType == 9 else sub
            if sub.LookupType != 2: continue
            glyphs = sub.Coverage.glyphs
            if sub.Format == 1:
                for g, pairs in zip(glyphs, sub.PairSet):
                    keep = [r for r in pairs.PairValueRecord if space not in (g, r.SecondGlyph)]
                    dropped += len(pairs.PairValueRecord) - len(keep)
                    pairs.PairValueRecord = keep; pairs.PairValueCount = len(keep)
            else:
                if space in glyphs: glyphs.remove(space); dropped += 1
                sub.ClassDef1.classDefs.pop(space, None); sub.ClassDef2.classDefs.pop(space, None)
    print('pairs with the space dropped:', dropped)


free_the_space(f, cm[32])
f.save(out)
print('saved', os.path.getsize(out), 'bytes; missing:', [c for c in '·»×…!?+0123456789’“”' if ord(c) not in cm])
