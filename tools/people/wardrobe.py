"""Clothes, hats, tools and loads for the villagers, built around the two figures in their rest pose (glTF axes: x = their left, y up, z ahead).
Every piece is a list of flat triangles: corner positions, a region code (whose colour it takes) or a colour of its own, bones and weights."""
from peoplelib import *
SKIN,SHIRT,LEGS,LEATHER,HAIR,DARK,WHITE,ACCENT,OWN,GLOW=range(10)
def hexc(h): return tuple(int(h[i:i+2],16)/255. for i in (1,3,5))
WOOD=hexc('#6b4a32'); WOOD2=hexc('#8a6444'); IRON=hexc('#50535a'); STRAW=hexc('#d6a94f'); STRAW2=hexc('#b98a3c'); WHEAT=hexc('#d9b65a')
CANVAS=hexc('#b89e70'); BRASS=hexc('#d4a64a'); FELT=hexc('#4d2a20'); CLOTH=hexc('#eee8da'); APPLE=hexc('#c8322a'); FROG=hexc('#5fae3a'); WATER=hexc('#7fc4e6')
class Piece:
    def __init__(s,P): s.P=P; s.p=[]; s.r=[]; s.c=[]; s.b=[]; s.w=[]
    def tri(s,q,region,col,weight):
        for x in q:
            s.p.append(np.asarray(x,float)); bw=weight(np.asarray(x,float)) if callable(weight) else [(weight,1.)]
            bw=sorted(bw,key=lambda t:-t[1])[:3]; t=sum(k for _,k in bw)
            s.b.append([s.P.bones.index(n) for n,_ in bw]+[0]*(3-len(bw))); s.w.append([k/t for _,k in bw]+[0.]*(3-len(bw)))
            s.r.append(region); s.c.append(col)
    def quad(s,a,b,c,d,*k): s.tri((a,b,c),*k); s.tri((a,c,d),*k)
    # frames: M maps local (x right, y up, z ahead) to the figure
    def box(s,M,c,size,region,col,weight):
        h=np.array(size)/2.; c=np.array(c,float)
        V=[M(c+h*np.array(k)) for k in [(-1,-1,-1),(1,-1,-1),(1,1,-1),(-1,1,-1),(-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1)]]
        for a,b,d,e in [(1,0,3,2),(4,5,6,7),(0,4,7,3),(5,1,2,6),(3,7,6,2),(0,1,5,4)]: s.quad(V[a],V[b],V[d],V[e],region,col,weight)
    def tube(s,M,rings,region,col,weight,n=10,caps=(True,True),axis=1,arc=None):
        """rings: (height, radius) or (height, rx, rz) or with a colour at the end; along the local y (axis 1) or z (axis 2)"""
        R=[]
        for g in rings:
            h,rx,rz=g[0],g[1],g[2] if len(g)>2 else g[1]; cx,cz=(g[3] if len(g)>3 else (0,0))
            a=np.linspace(0,2*np.pi,n,endpoint=False)
            pts=[(cx+rx*np.sin(t),h,cz+rz*np.cos(t)) for t in a]
            if axis==2: pts=[(x,-z,y) for x,y,z in pts]
            R.append([M(np.array(q)) for q in pts])
        for i in range(len(R)-1):
            reg,cl=(region[i],col[i]) if isinstance(region,list) else (region,col)
            for k in range(n):
                l=(k+1)%n; s.quad(R[i][k],R[i][l],R[i+1][l],R[i+1][k],reg,cl,weight)
        for end,on in zip((0,-1),caps):
            if on:
                m=sum(R[end])/n; reg,cl=(region[end],col[end]) if isinstance(region,list) else (region,col)
                for k in range(n):
                    l=(k+1)%n; q=(m,R[end][k],R[end][l]) if end else (m,R[end][l],R[end][k]); s.tri(q,reg,cl,weight)
    def ball(s,M,c,r,region,col,weight,n=8,m=5,cut=None):
        c=np.array(c,float); r=np.array(r if np.ndim(r) else (r,r,r),float)
        g=[[M(c+r*np.array([np.sin(np.pi*j/m)*np.sin(2*np.pi*k/n),-np.cos(np.pi*j/m),np.sin(np.pi*j/m)*np.cos(2*np.pi*k/n)])) for k in range(n)] for j in range(m+1)]
        for j in range(m):
            for k in range(n):
                l=(k+1)%n
                if cut is not None:
                    mid=(np.array([np.sin(np.pi*(j+.5)/m)*np.sin(2*np.pi*(k+.5)/n),-np.cos(np.pi*(j+.5)/m),np.sin(np.pi*(j+.5)/m)*np.cos(2*np.pi*(k+.5)/n)]))
                    if cut(mid): continue
                if j: s.tri((g[j][k],g[j][l],g[j+1][l]) if j<m-1 else (g[j][k],g[j][l],g[j+1][l]),region,col,weight)
                if j<m-1: s.tri((g[j][k],g[j+1][l],g[j+1][k]),region,col,weight)
    def done(s):
        p=np.array(s.p); f=np.arange(len(p)).reshape(-1,3); n=np.cross(p[f[:,1]]-p[f[:,0]],p[f[:,2]]-p[f[:,0]]); ln=np.linalg.norm(n,axis=1)
        keep=ln>1e-10; n=(n/np.maximum(ln,1e-12)[:,None])[keep]; f=f[keep]; i=f.reshape(-1)
        return dict(v=p[i],n=np.repeat(n,3,0),f=np.arange(len(i)).reshape(-1,3),code=np.array(s.r)[i],col=np.array(s.c)[i],j=np.array(s.b)[i],w=np.array(s.w)[i])
I=lambda q:q
def frame(o,x,y,z):
    o,x,y,z=[np.asarray(k,float) for k in (o,x,y,z)]
    return lambda q:o+x*q[0]+y*q[1]+z*q[2]
def smooth(a,b,x): t=np.clip((x-a)/(b-a),0,1); return t*t*(3-2*t)

def shell(P,B,ys,n,grow,flare,lo=0.,limbs=True):
    """rings around the body at the given heights (top first), no closer than `grow`, never narrower than the ring above"""
    ang=np.linspace(0,2*np.pi,n,endpoint=False); arm=np.isin(B['j'],[P.bones.index(b) for b in P.bones if 'arm' in b.lower() or 'hand' in b.lower()])
    body=(B['w']*arm).sum(1)<.3; V=B['v'][body]; out=[]; last=None
    for i,y in enumerate(ys):
        band=V[np.abs(V[:,1]-y)<.07]; cz=(band[:,2].min()+band[:,2].max())/2; t=np.arctan2(band[:,0],band[:,2]-cz); r=np.hypot(band[:,0],band[:,2]-cz)
        rx=np.abs(band[:,0]).max()+grow; rz=(band[:,2].max()-band[:,2].min())/2+grow
        if last is not None: rx=max(rx,last[0]+flare[i]); rz=max(rz,last[1]+flare[i])
        # an oval that holds every point of the body at this height
        k=max(1.,(np.sqrt((band[:,0]/rx)**2+((band[:,2]-cz)/rz)**2)).max()+.0)
        if k>1: rx*=min(k,1.06); rz*=min(k,1.06)
        last=(rx,rz); out.append(np.stack([rx*np.sin(ang),np.full(n,y),cz+rz*np.cos(ang)],1))
    return out
def skirtw(P,waist,knee,stiff=.12):
    def w(q):
        s=float(np.clip(.5+q[0]/.24,0,1))
        if q[1]>knee-.02:
            a=float(smooth(waist-.02,knee,q[1])) if waist>knee else 0; a=float(np.clip((waist-q[1])/(waist-knee),0,1)); a=(1-stiff)*a*a*(3-2*a)
            return [('hips',1-a),('thighL',a*s),('thighR',a*(1-s))]
        return [('hips',stiff),('shinL',(1-stiff)*s),('shinR',(1-stiff)*(1-s))]
    return w
def rings_to(pc,R,region,col,weight,lo=0,hi=None,reverse=False):
    n=len(R[0]); hi=n if hi is None else hi
    for i in range(len(R)-1):
        reg,cl=(region[i],col[i]) if isinstance(region,list) else (region,col)
        for k in range(lo,hi):
            a,b=k%n,(k+1)%n; pc.quad(R[i+1][a],R[i+1][b],R[i][b],R[i][a],reg,cl,weight)
def hem(R,by,every=2):   # an uneven lower edge
    R[-1]=R[-1].copy(); R[-1][::every,1]-=by; return R

def wardrobe(P,B,rig):
    J=P.rest; man=rig=='man'; out={}
    hipsY,kneeY=J['hips'][1],J['shinL'][1]; waist=hipsY+(.075 if man else .09); H=J['head']; top=B['v'][:,1].max()
    def piece(name,build):
        pc=Piece(P); build(pc); out[name]=pc.done()
    cream=(1,1,1)
    # ---- clothes
    def tunic(pc):
        R=hem(shell(P,B,[waist+.03,waist-.03,hipsY-.06,hipsY-.13,hipsY-.21,kneeY+.15],14,.02,[0,.0,.012,.014,.014,.018]),.02)
        rings_to(pc,[r for r in R[1:]],SHIRT,cream,skirtw(P,waist,kneeY))
        b=[r.copy() for r in shell(P,B,[waist+.022,waist-.034],14,.026,[0,0])]; rings_to(pc,b,LEATHER,cream,lambda q:[('hips',.6),('spine',.4)])
        for k in range(14): pc.tri((b[0][k],b[0][(k+1)%14],np.array([0,waist+.02,b[0][k][2]*0+J['hips'][2]])),LEATHER,cream,lambda q:[('hips',.6),('spine',.4)])
        z=b[0][0][2]; pc.box(I,(0,waist-.006,z+.004),(.05,.05,.012),OWN,BRASS,'hips')
    piece('tunic',tunic)
    def longskirt(region,name):
        def f(pc):
            R=hem(shell(P,B,[waist+.02,waist-.05,hipsY-.09,hipsY-.24,kneeY,kneeY-.16,.12],14,.02,[0,.004,.012,.02,.022,.02,.022]),.012)
            rings_to(pc,R,region,cream,skirtw(P,waist,kneeY,.1))
            b=shell(P,B,[waist+.03,waist-.03],14,.027,[0,0]); rings_to(pc,b,LEATHER if name=='robe' else ACCENT,cream,lambda q:[('hips',.6),('spine',.4)])
        piece(name,f)
    longskirt(LEGS,'skirt'); longskirt(SHIRT,'robe')
    def apron(pc):
        chest=J['chest'][1]+.12
        R=shell(P,B,[waist+.03,waist-.05,hipsY-.06,hipsY-.14,hipsY-.23,kneeY+.03],20,.04,[0,.004,.012,.014,.014,.018])
        rings_to(pc,R,ACCENT,cream,skirtw(P,waist,kneeY),-4,4)
        U=shell(P,B,[chest,(chest+waist)/2,waist+.03],20,.02,[0,-1,-1]); wt=lambda q:[('chest',float(smooth(waist,chest,q[1]))),('spine',1-float(smooth(waist,chest,q[1])))]
        rings_to(pc,U,ACCENT,cream,wt,-2,2)
        b=shell(P,B,[waist+.035,waist-.005],14,.034,[0,0]); rings_to(pc,b,ACCENT,(.86,.86,.86),lambda q:[('hips',.6),('spine',.4)])
    piece('apron',apron)
    def cape(pc):
        sh=J['upperarmL'][1]; X=J['upperarmL'][0]; rows=[]
        for y,x,z in [(sh+.075,.09,-.055),(sh+.035,X+.03,-.09),(sh-.12,X+.07,-.17),(hipsY+.1,X+.08,-.2),(hipsY-.2,X+.09,-.22),(kneeY-.05,X+.11,-.25)]:
            rows.append(np.array([[x*np.sin(t),y,z*np.cos(t)+(.05 if y>sh else 0)*(1-np.cos(t))] for t in np.linspace(-1.25,1.25,7)]))
        def wt(q):
            a=float(smooth(sh-.1,kneeY,q[1])); a=float(np.clip((sh-q[1])/(sh-hipsY),0,1)); return [('chest',1-a),('hips',a)] if q[1]>hipsY-.1 else [('hips',.6),('thighL',.2 if q[0]>0 else .02),('thighR',.02 if q[0]>0 else .2)]
        for i in range(len(rows)-1):
            for k in range(6): pc.quad(rows[i+1][k+1],rows[i+1][k],rows[i][k],rows[i][k+1],ACCENT,cream,wt)
        pc.tube(I,[(sh+.05,.095,.085,(0,-.0)),(sh+.09,.078,.075,(0,.005))],ACCENT,(.8,.8,.8),'chest',10,(False,False))
    piece('cape',cape)
    # ---- heads
    hb=(B['w']*(B['j']==P.bones.index('head'))).sum(1); sk=B['v'][(hb>.6)&(B['v'][:,1]>top-.125)]
    ry=.09; c=np.array([0,top-ry,(sk[:,2].min()+min(sk[:,2].max(),.155))/2]); rx,rz=np.abs(sk[:,0]).max()+.002,(min(sk[:,2].max(),.155)-sk[:,2].min())/2+.002
    hd=lambda q:c+np.array(q,float)
    def straw(pc):
        y=ry*.42; pc.tube(hd,[(y-.012,.235),(y+.012,.245)],OWN,STRAW2,'head',12,(True,True)); pc.tube(hd,[(y+.01,.125,.135),(y+.05,.122,.132)],ACCENT,cream,'head',12,(False,False))
        pc.tube(hd,[(y+.05,.121,.131),(y+.105,.1,.11),(y+.125,.05,.055)],OWN,STRAW,'head',12,(False,True))
    piece('hat_straw',straw)
    def felt(pc):
        y=ry*.45; pc.tube(hd,[(y-.01,.2,.225),(y+.012,.205,.23)],OWN,FELT,'head',12); pc.tube(hd,[(y+.012,.115,.13),(y+.035,.113,.128)],ACCENT,cream,'head',12,(False,False))
        pc.tube(hd,[(y+.035,.112,.127),(y+.15,.09,.105),(y+.16,.05,.06)],OWN,FELT,'head',12,(False,True))
        M=frame(hd((.1,y+.03,-.03)),(1,0,0),(.25,.9,-.35),(0,.35,.9)); pc.box(M,(0,.12,0),(.012,.24,.05),OWN,CLOTH,'head')
    piece('hat_felt',felt)
    def hood(pc):
        pc.ball(hd,(0,-.01,-.012),(rx+.032,ry+.03,rz+.03),SHIRT,cream,'head',12,8,cut=lambda m:m[2]>.52 and m[1]<.62)
        sh=J['neck'][1]; pc.tube(I,[(sh-.075,.17,.13,(0,-.01)),(sh+.01,.12,.105,(0,0)),(sh+.07,.095,.1,(0,-.005))],SHIRT,(.92,.92,.92),lambda q:[('chest',.7),('neck',.3)],12,(False,False))
    piece('hood',hood)
    def cap(pc):
        pc.ball(hd,(0,.0,-.005),(rx+.017,ry+.018,rz+.016),ACCENT,cream,'head',10,8,cut=lambda m:m[1]<.22)
        pc.tube(hd,[(ry*.17,rx+.02,rz+.019),(ry*.36,rx+.02,rz+.019)],ACCENT,(.82,.82,.82),'head',10,(False,False))
    piece('cap',cap)
    def kerchief(pc):
        pc.ball(hd,(0,-.005,-.008),(rx+.026,ry+.022,rz+.024),ACCENT,cream,'head',12,8,cut=lambda m:(m[2]>.3 and m[1]<.42) or m[1]<-.55)
        pc.box(hd,(0,-.115,-rz-.012),(.035,.09,.02),ACCENT,(.85,.85,.85),'head')
    piece('kerchief',kerchief)
    def goggles(pc):
        pc.tube(hd,[(.03,rx+.012,rz+.012),(.058,rx+.012,rz+.012)],LEATHER,cream,'head',12,(False,False))
        for x in (-.038,.038): pc.tube(frame(hd((x,.044,rz+.002)),(1,0,0),(0,0,1),(0,-1,0)),[(-.01,.03),(.025,.028)],OWN,BRASS,'head',8); pc.tube(frame(hd((x,.044,rz+.026)),(1,0,0),(0,0,1),(0,-1,0)),[(0,.021),(.003,.02)],OWN,(.65,.85,.95),'head',8)
    piece('goggles',goggles)
    chin=np.array([0,c[1]-.128,c[2]+.062])
    def beard(long):
        def f(pc):
            M=lambda q:chin+np.array(q,float)
            pc.ball(M,(0,-.005,.0),(.062,.05,.042),HAIR,cream,'head',8,5,cut=lambda m:m[2]<-.5)
            if long: pc.tube(M,[(-.17,.012,.012,(0,.01)),(-.11,.036,.026,(0,.008)),(-.03,.055,.036,(0,.002))],HAIR,(.95,.95,.95),lambda q:[('head',.65),('chest',.35)],8,(True,False))
        return f
    piece('beard',beard(False)); piece('beard_long',beard(True))
    def bun(pc): pc.ball(hd,(0,.03,-rz-.03),(.052,.052,.045),HAIR,cream,'head',8,5)
    piece('bun',bun)
    def braid(pc):
        q=[(0,-.03,-rz-.005,.036),(0,-.09,-rz-.02,.034),(.005,-.15,-rz-.022,.03),(0,-.21,-rz-.02,.027),(-.004,-.265,-rz-.018,.023)]
        for i,(x,y,z,r) in enumerate(q): pc.ball(hd,(x,y,z),(r,r*1.15,r),HAIR,(1,1,1) if i%2 else (.88,.88,.88),(lambda i:lambda _:[('head',1-i*.22),('chest',i*.22+1e-3)])(i),7,4)
        pc.ball(hd,(0,-.3,-rz-.016),(.018,.026,.018),ACCENT,cream,lambda _:[('head',.1),('chest',.9)],6,4)
    piece('braid',braid)
    # ---- hands: where the fist is and which way it holds, taken from the movement the tool is for
    d=J['handR']-J['forearmR']; d/=np.linalg.norm(d); palm=J['handR']+d*.085; dl=J['handL']-J['forearmL']; dl/=np.linalg.norm(dl); palmL=J['handL']+dl*.085
    iR,iL=P.bones.index('handR'),P.bones.index('handL')
    def toward_left(clip):
        """the way from the right fist to the left one, seen from the right hand, over the whole movement"""
        k=P.info['clips'][clip]; s=np.zeros(3)
        for r in range(k['row'],k['row']+k['count']):
            R,L=P.m[r,iR],P.m[r,iL]; pl=L[:,:3]@palmL+L[:,3]; s+=np.linalg.solve(R[:,:3],pl-R[:,3])-palm
        s/=k['count']; return s/np.linalg.norm(s),np.linalg.norm(s)
    def grip(a,up=None):
        a=np.asarray(a,float); a/=np.linalg.norm(a); u=-d if up is None else np.asarray(up,float); u=u-a*(u@a); u/=np.linalg.norm(u); return frame(palm,np.cross(u,a),u,a)
    fwd=grip((0,0,1))
    def tool(name,M,build): piece(name,lambda pc:build(pc,M))
    a,_=toward_left('dig')
    tool('shovel',grip(a),lambda pc,M:(pc.tube(M,[(-.35,.016),(.85,.016)],OWN,WOOD2,'handR',6,axis=2),pc.box(M,(0,0,.98),(.2,.02,.28),OWN,IRON,'handR'),pc.box(M,(0,0,-.36),(.12,.03,.03),OWN,WOOD,'handR')))
    a,_=toward_left('chop')
    tool('axe',grip(a),lambda pc,M:(pc.tube(M,[(-.3,.016),(.42,.018)],OWN,WOOD2,'handR',6,axis=2),pc.box(M,(0,-.06,.4),(.03,.17,.09),OWN,IRON,'handR'),pc.box(M,(0,-.145,.4),(.012,.03,.14),OWN,(.75,.77,.8),'handR')))
    a,_=toward_left('harvest')
    tool('hoe',grip(a),lambda pc,M:(pc.tube(M,[(-.25,.015),(1.0,.015)],OWN,WOOD2,'handR',6,axis=2),pc.box(M,(0,-.07,.99),(.16,.12,.02),OWN,IRON,'handR')))
    tool('sickle',fwd,lambda pc,M:(pc.tube(M,[(-.06,.016),(.09,.014)],OWN,WOOD,'handR',6,axis=2),[pc.box(frame(M((0,np.sin(t)*.11-.0,.09+.11-np.cos(t)*.11)),M((1,0,0))-M((0,0,0)),(M((0,1,0))-M((0,0,0)))*np.cos(t)-(M((0,0,1))-M((0,0,0)))*np.sin(t),(M((0,0,1))-M((0,0,0)))*np.cos(t)+(M((0,1,0))-M((0,0,0)))*np.sin(t)),(0,0,0),(.008,.03,.075),OWN,(.7,.72,.76),'handR') for t in np.linspace(.2,2.6,6)]))
    tool('hammer',fwd,lambda pc,M:(pc.tube(M,[(-.07,.014),(.27,.014)],OWN,WOOD2,'handR',6,axis=2),pc.box(M,(0,.0,.27),(.05,.14,.06),OWN,IRON,'handR')))
    sd=d*0+np.array([0,-1,0]); st=grip((0,0,1)); up=frame(palm,(1,0,0),(0,0,1),(0,1,0))
    # sticks stand upright beside a hanging arm: the arm hangs along -y then, so "up" is back along the forearm
    al=frame(palm,(0,0,1),np.cross(-d,(0,0,1)),-d)
    tool('staff',al,lambda pc,M:(pc.tube(M,[(-.62,.014),(.72,.02)],OWN,WOOD,'handR',6,axis=2),pc.ball(M,(0,0,.74),.034,OWN,WOOD2,'handR',6,4)))
    def crook(pc,M):
        pc.tube(M,[(-.62,.013),(.7,.015)],OWN,WOOD2,'handR',6,axis=2); prev=None
        for t in np.linspace(0,3.9,7):
            q=(.085-np.cos(t)*.085,0,.7+np.sin(t)*.085)
            if prev is not None:
                m=(np.array(q)+prev)/2; pc.box(M,m,(.03,.03,.055),OWN,WOOD2,'handR')
            prev=np.array(q)
    tool('crook',al,crook)
    a,_=toward_left('fish')
    tool('rod',grip(a+np.array([0,.0,.35])),lambda pc,M:(pc.tube(M,[(-.25,.014),(.8,.011),(2.0,.005)],OWN,WOOD2,'handR',5,axis=2),pc.box(M,(0,-.55,1.99),(.004,1.1,.004),OWN,(.9,.9,.9),'handR')))
    def bucket(pc,M):
        N=lambda q:M(np.array([q[0],q[1]-.0,q[2]])); 
        pc.tube(N,[(-.34,.085),(-.12,.115)],OWN,WOOD2,'handR',10,(True,False)); pc.tube(N,[(-.27,.1),(-.25,.1)],OWN,IRON,'handR',10,(False,False)); pc.tube(N,[(-.15,.108),(-.145,.108)],OWN,WATER,'handR',10,(False,True))
        pc.box(N,(-.1,-.06,0),(.008,.13,.012),OWN,IRON,'handR'); pc.box(N,(.1,-.06,0),(.008,.13,.012),OWN,IRON,'handR'); pc.box(N,(0,0,0),(.2,.01,.012),OWN,IRON,'handR')
    tool('bucket',frame(palm,(0,0,1),-d,np.cross((0,0,1),-d)),bucket)
    def lantern(pc,M):
        pc.box(M,(0,-.2,0),(.09,.13,.09),GLOW,(1.,.78,.42),'handR'); pc.box(M,(0,-.275,0),(.11,.02,.11),OWN,IRON,'handR'); pc.box(M,(0,-.125,0),(.11,.02,.11),OWN,IRON,'handR'); pc.box(M,(0,-.06,0),(.01,.12,.05),OWN,IRON,'handR')
    tool('lantern',frame(palm,(0,0,1),-d,np.cross((0,0,1),-d)),lantern)
    # ---- loads
    back=lambda q:np.array([0,J['chest'][1]+.1,J['chest'][2]-.12])+np.array(q,float)
    def sack(pc): pc.ball(back,(0,.0,-.12),(.17,.21,.13),OWN,CANVAS,'chest',9,6); pc.ball(back,(.02,.215,-.1),(.05,.05,.045),OWN,(.6,.5,.33),'chest',7,4)
    piece('sack',sack)
    def pack(pc):
        pc.box(back,(0,-.02,-.12),(.34,.42,.2),OWN,(.5,.35,.22),'chest'); pc.box(back,(0,.13,-.125),(.36,.13,.22),OWN,(.42,.28,.17),'chest'); pc.box(back,(0,.03,-.23),(.05,.06,.02),OWN,BRASS,'chest')
        pc.tube(frame(back((0,.25,-.11)),(0,1,0),(1,0,0),(0,0,1)),[(-.24,.065),(.24,.065)],ACCENT,cream,'chest',8); pc.box(back,(-.2,-.08,-.12),(.07,.16,.12),OWN,(.6,.45,.28),'chest')
    piece('pack',pack)
    def logs(pc):
        s0=np.array([J['upperarmR'][0]*.75,J['upperarmR'][1]+.13,J['upperarmR'][2]])
        for i,(x,y) in enumerate([(-.06,0),(.06,0),(0,.1)]): pc.tube(frame(s0+np.array([x,y,0]),(1,0,0),(0,0,1),(0,-1,0)),[(-.45,.055),(.45,.055)],[OWN],[WOOD if i else WOOD2],'chest',7,(True,True))
    piece('logs',logs)
    k=P.info['clips']['walk_carry']; hold=np.zeros(3); iC=P.bones.index('chest')
    for r in range(k['row'],k['row']+k['count']):
        R,L,C=P.m[r,iR],P.m[r,iL],P.m[r,iC]; m=((R[:,:3]@palm+R[:,3])+(L[:,:3]@palmL+L[:,3]))/2; hold+=np.linalg.solve(C[:,:3],m-C[:,3])/k['count']
    arms=lambda q:hold+np.array(q,float)
    def basket(pc):
        pc.tube(arms,[(-.08,.12,.1),(.07,.17,.14)],OWN,(.62,.44,.22),'chest',10,(True,False)); pc.tube(arms,[(.055,.176,.146),(.085,.176,.146)],OWN,(.5,.34,.17),'chest',10,(False,False))
        pc.ball(arms,(0,.06,0),(.15,.05,.12),OWN,(.5,.62,.28),'chest',8,4)
        for x,z in [(-.08,.03),(.0,-.05),(.07,.04),(.0,.06)]: pc.ball(arms,(x,.105,z),.042,OWN,APPLE,'chest',6,4)
    piece('basket',basket)
    def sheaf(pc):
        M=frame(arms((0,.07,.02)),(0,0,1),(.94,.34,0),(-.34,.94,0)); pc.tube(M,[(-.42,.1),(-.05,.055),(.18,.1),(.42,.15)],OWN,WHEAT,'chest',9); pc.tube(M,[(-.08,.066),(-.02,.066)],OWN,STRAW2,'chest',9,(False,False))
        rng=np.random.default_rng(3)
        for _ in range(9): q=rng.uniform(-.11,.11,2); pc.box(M,(q[0],.47,q[1]),(.022,.13,.022),OWN,(.9,.76,.4),'chest')
    piece('sheaf',sheaf)
    def plough(pc):
        w='Root'; k=P.info['clips']['plough']; h=[]
        for i,pp in ((iR,palm),(iL,palmL)): h.append(np.mean([P.m[r,i][:,:3]@pp+P.m[r,i][:,3] for r in range(k['row'],k['row']+k['count'])],0))
        mid=(h[0]+h[1])/2; beam=np.array([mid[0],.34,mid[2]+.62])
        def bar(a,b,t,col):
            a,b=np.array(a,float),np.array(b,float); z=b-a; L=np.linalg.norm(z); z/=L; x=np.cross((0,1,0),z); x/=np.linalg.norm(x); pc.box(frame((a+b)/2,x,np.cross(z,x),z),(0,0,0),(t,t,L),OWN,col,w)
        for q,sx in ((h[0],-.05),(h[1],.05)): bar(q+np.array([0,.03,-.1]),beam+np.array([sx,-.06,.05]),.042,WOOD2)
        bar(beam*np.array([1,1,1])+np.array([0,.03,-.12]),beam+np.array([0,.02,1.0]),.075,WOOD); bar((h[0]*.55+beam*.45),(h[1]*.55+beam*.45),.032,WOOD)
        bar(beam+np.array([0,.02,.12]),beam+np.array([0,-.27,.2]),.05,WOOD); pc.box(frame(beam+np.array([0,-.27,.27]),(1,0,0),(0,.86,.5),(0,-.5,.86)),(0,0,0),(.2,.035,.34),OWN,IRON,w)
        pc.tube(frame(beam+np.array([0,-.14,.98]),(0,1,0),(1,0,0),(0,0,1)),[(-.03,.2),(.03,.2)],OWN,WOOD2,w,10); pc.tube(frame(beam+np.array([0,-.14,.98]),(0,1,0),(1,0,0),(0,0,1)),[(-.05,.04),(.05,.04)],OWN,IRON,w,6)
    piece('plough',plough)
    # ---- what accidents leave on people
    def frog(pc):
        q=lambda p:hd((0,ry+.02,.0))+np.array(p,float)
        pc.ball(q,(0,.03,0),(.06,.042,.07),OWN,FROG,'head',8,5)
        for x in (-.03,.03): pc.ball(q,(x,.075,.035),.02,OWN,(.85,.9,.6),'head',6,4); pc.box(q,(x,.082,.052),(.014,.014,.006),OWN,(.05,.05,.05),'head'); pc.ball(q,(x*2.1,.012,-.03),(.024,.02,.045),OWN,(.3,.55,.2),'head',6,4)
    piece('frog',frog)
    def sheet(pc):
        R=[]; 
        for y,x,z in [(ry+.03,.03,.03),(ry*.75,rx+.03,rz+.03),(0,rx+.06,rz+.05),(-.2,.17,.15),(-.42,.27,.2),(-.62,.31,.24)]: R.append(np.array([hd((x*np.sin(t)*(1+(.07 if i%2 else -.03)*(y<-.1)),y,z*np.cos(t)*(1+(.09 if i%2 else -.03)*(y<-.1)))) for i,t in enumerate(np.linspace(0,2*np.pi,14,endpoint=False))]))
        rings_to(pc,R,OWN,CLOTH,lambda q:[('head',float(np.clip((q[1]-J['neck'][1])/.1,0,1))),('chest',1-float(np.clip((q[1]-J['neck'][1])/.1,0,1)))])
    piece('sheet',sheet)
    return out
