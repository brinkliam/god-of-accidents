"""The picture people see when somebody sends them the link: the village as it is, with the title on it.

    python make_preview.py village.png ../../web/preview.jpg

The village is a picture of the running game without its interface (Remote.cs: size 1200 630 1, start sandbox 159,
quality 2, cam 0 2 46 180 36, bare village).
"""
import os
import sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont
F = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../Assets/GodOfAccidents/Resources/UI/Fredoka-Bold.ttf')
S = 2; W, H = 1200 * S, 630 * S
im = Image.open(sys.argv[1]).convert('RGB').resize((W, H), Image.LANCZOS)
# a little darker towards the top, so that the words stand out from the roofs
shade = Image.new('L', (1, H)); [shade.putpixel((0, y), int(max(0, 150 * (1 - y / (H * 0.62))))) for y in range(H)]
im = Image.composite(Image.new('RGB', (W, H), (24, 14, 30)), im, shade.resize((W, H)))

def word(text, size, y, fill, stroke, space, topple=None):
    font = ImageFont.truetype(F, size * S)
    wide = [font.getlength(c) + space * S for c in text]; x = (W - sum(wide) + space * S) / 2
    for i, c in enumerate(text):
        pad = 60 * S; g = Image.new('RGBA', (int(wide[i]) + 2 * pad, size * S * 2 + 2 * pad)); d = ImageDraw.Draw(g)
        d.text((pad, pad + 7 * S), c, font=font, fill=(42, 26, 16, 255), stroke_width=int(stroke * S * 1.15), stroke_fill=(42, 26, 16, 255))
        d.text((pad, pad), c, font=font, fill=fill, stroke_width=int(stroke * S), stroke_fill=(74, 42, 18, 255))
        dy = 0
        if topple == i: g = g.rotate(-17, Image.BICUBIC, center=(pad + wide[i] * .5, pad + size * S)); dy = 7 * S
        im.paste(g, (int(x - pad), int(y * S - pad + dy)), g); x += wide[i]

word('GOD OF', 84, 34, (255, 241, 208, 255), 5, 6)
word('ACCIDENTS', 172, 106, (255, 201, 60, 255), 8, 3, topple=6)
f = ImageFont.truetype(F, 40 * S); t = 'One little push. A whole village in trouble.'; d = ImageDraw.Draw(im)
d.text(((W - f.getlength(t)) / 2, 318 * S), t, font=f, fill=(255, 248, 230), stroke_width=5 * S, stroke_fill=(38, 22, 30))
im.resize((1200, 630), Image.LANCZOS).save(sys.argv[2], quality=86, optimize=True, progressive=True)
print(os.path.getsize(sys.argv[2]) // 1024, 'KB')
