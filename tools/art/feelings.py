"""Draws Resources/Textures/Feelings.png: a 4x4 sheet of the little pictures shown over villagers' heads (sticker style:
strong colour, dark outline, cream edge so they read against grass, snow and thatch alike). Cell 0 is the soft shadow under feet.
usage: feelings.py out.png"""
import sys, math
from PIL import Image, ImageDraw, ImageFilter, ImageChops
S=512                          # one cell while drawing (four times the final size)
INK=(46,34,40,255); CREAM=(255,248,230,255)
def cell(): return Image.new('RGBA',(S,S),(0,0,0,0))
def sticker(paint,ink=16,edge=15):
    """paint(draw) fills the coloured shapes; outline and cream edge are grown from what it painted"""
    im=cell(); paint(ImageDraw.Draw(im)); a=im.getchannel('A')
    def grow(m,r):
        m=m.filter(ImageFilter.GaussianBlur(r*.62)); return m.point(lambda v:255 if v>34 else 0).filter(ImageFilter.GaussianBlur(1.6))
    dark=grow(a,ink); light=grow(dark,edge)
    out=cell(); out.paste(Image.new('RGBA',(S,S),CREAM),(0,0),light); out.paste(Image.new('RGBA',(S,S),INK),(0,0),dark)
    return Image.alpha_composite(out,im)
def poly(cx,cy,pts): return [(cx+x,cy+y) for x,y in pts]
def star(cx,cy,r,n=5,k=.46,turn=-90): return [(cx+(r if i%2==0 else r*k)*math.cos(math.radians(turn+i*180/n)),cy+(r if i%2==0 else r*k)*math.sin(math.radians(turn+i*180/n))) for i in range(2*n)]
def thick(d,pts,w,c):
    d.line(pts,fill=c,width=w,joint='curve')
    for x,y in pts: d.ellipse((x-w/2,y-w/2,x+w/2,y+w/2),fill=c)
def shadow():
    im=cell(); px=im.load(); c=(S-1)/2
    for y in range(S):
        for x in range(S):
            r=math.hypot(x-c,y-c)/c
            if r<1: px[x,y]=(255,255,255,int(255*(1-r)**1.35))
    return im
def heart(d):
    red=(232,64,84,255); pts=[]
    for i in range(120):
        t=i/120*2*math.pi; pts.append((256+9.6*16*math.sin(t)**3,240-9.6*(13*math.cos(t)-5*math.cos(2*t)-2*math.cos(3*t)-math.cos(4*t))))
    d.polygon(pts,fill=red); d.ellipse((150,140,214,196),fill=(255,150,160,255))
def note(d):
    c=(255,92,158,255); d.ellipse((112,318,216,398),fill=c); d.ellipse((290,284,394,364),fill=c)
    thick(d,[(202,350),(202,142)],24,c); thick(d,[(380,316),(380,108)],24,c); d.polygon([(190,130),(392,94),(392,160),(190,196)],fill=c)
def shout(d):
    c=(240,74,52,255); d.polygon([(206,96),(306,96),(284,310),(228,310)],fill=c); d.ellipse((214,340,298,424),fill=c)
def puzzled(d):
    c=(108,164,255,255); pts=[(256+92*math.cos(math.radians(a)),180+84*math.sin(math.radians(a))) for a in range(-190,62,8)]
    thick(d,pts+[(258,276),(256,312)],50,c); d.ellipse((222,352,292,422),fill=c)
def angry(d):
    c=(222,44,44,255)
    for sx in(-1,1):
        for sy in(-1,1):
            q=[(256+sx*(38+118*(1-math.cos(t))),256+sy*(38+118*(1-math.sin(t)))) for t in [i/10*math.pi/2 for i in range(11)]]
            thick(d,q,40,c)
def dizzy(d):
    c=(250,196,52,255)
    d.arc((86,190,426,366),0,360,fill=(140,120,220,255),width=22)
    for x,y,r in((128,214,62),(396,236,56),(250,376,66)): d.polygon(star(x,y,r),fill=c)
def laugh(d):
    d.ellipse((92,92,420,420),fill=(255,206,64,255)); e=INK
    for sx in(-1,1): thick(d,[(256+sx*112,216),(256+sx*74,186),(256+sx*36,216)],22,e)
    d.pieslice((158,196,354,376),0,180,fill=(140,34,44,255)); d.rectangle((176,284,336,302),fill=(255,255,255,255))
    for sx in(-1,1): d.ellipse((256+sx*142-24,262,256+sx*142+24,326),fill=(110,190,240,255))
def sad(d):
    c=(84,164,232,255); pts=[(256,84)]
    for i in range(41):
        a=math.radians(-28+i/40*236); pts.append((256+122*math.cos(a),302+122*math.sin(a)))
    d.polygon(pts,fill=c); d.ellipse((184,286,232,352),fill=(196,228,255,255))
def coin(d):
    d.ellipse((104,104,408,408),fill=(236,170,40,255)); d.ellipse((136,136,376,376),fill=(255,214,86,255)); d.polygon(star(256,260,84),fill=(224,150,30,255))
def sleepy(d):
    c=(170,160,255,255)
    for x,y,s,w in((92,260,130,34),(232,150,104,28),(350,72,78,22)): thick(d,[(x,y),(x+s,y),(x,y+s),(x+s,y+s)],w,c)
def idea(d):
    d.ellipse((132,72,380,320),fill=(255,220,70,255)); d.polygon([(186,290),(326,290),(306,352),(206,352)],fill=(255,220,70,255))
    d.rounded_rectangle((200,352,312,424),18,fill=(150,150,164,255)); thick(d,[(214,226),(236,190),(256,232),(276,190),(298,226)],14,(214,140,24,255))
def talk(d):
    d.ellipse((72,96,440,350),fill=(255,255,255,255)); d.polygon([(140,300),(124,424),(244,336)],fill=(255,255,255,255))
    for x in(168,256,344): d.ellipse((x-25,198,x+25,248),fill=(92,104,130,255))
def onestar(d): d.polygon(star(256,266,178,k=.5),fill=(255,206,60,255)); d.polygon(star(240,250,84,k=.5),fill=(255,236,150,255))
def fright(d):
    c=(120,190,240,255)
    for a,l in((-90,1),(-48,.92),(-132,.92),(-12,.74),(-168,.74)):
        x=256+math.cos(math.radians(a))*70; y=330+math.sin(math.radians(a))*70; x2=256+math.cos(math.radians(a))*236*l; y2=330+math.sin(math.radians(a))*236*l
        px,py=-(y2-y),(x2-x); n=math.hypot(px,py); px,py=px/n*30,py/n*30; d.polygon([(x-px*.3,y-py*.3),(x2-px,y2-py),(x2+px,y2+py),(x+px*.3,y+py*.3)],fill=c); d.ellipse((x2-32,y2-32,x2+32,y2+32),fill=c)
def bee(d):
    d.ellipse((150,92,286,238),fill=(214,236,255,255)); d.ellipse((250,82,372,220),fill=(236,246,255,255))
    d.ellipse((104,186,408,392),fill=(255,200,44,255))
    for x in(204,276,344): d.chord((x-26,192,x+26,388),0,360,fill=INK)
    d.ellipse((132,250,168,288),fill=INK)
kinds=[None,heart,note,shout,puzzled,angry,dizzy,laugh,sad,coin,sleepy,idea,talk,onestar,fright,bee]
sheet=Image.new('RGBA',(S*4,S*4),(0,0,0,0))
for i,k in enumerate(kinds):
    im=shadow() if k is None else sticker(k)
    sheet.paste(im,((i%4)*S,(i//4)*S))
small=sheet.resize((512,512),Image.LANCZOS)
# colour bleeds under the see-through edge, so shrinking the picture far away leaves no dark rim
r,g,b,a=small.split(); fill=Image.new('RGBA',small.size,CREAM); fill.paste(small,(0,0),small); small=Image.merge('RGBA',(*fill.convert('RGB').split(),a))
small.save(sys.argv[1]); print(small.size)
if len(sys.argv)>2:
    bg=Image.new('RGBA',small.size,(108,146,84,255)); Image.alpha_composite(bg,small).save(sys.argv[2])
