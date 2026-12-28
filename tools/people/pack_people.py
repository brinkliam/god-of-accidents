"""Pack the villagers for the game: two figures, their clothes, hats, tools and loads, and every movement as a table of bone poses.
Writes one file, people.bytes, the movements used by the village only.
usage: pack_people.py <this folder> <out: people.bytes>"""
import sys, json, struct, zlib, time; sys.path.insert(0,sys.argv[1]); from wardrobe import *
S=sys.argv[1]; OUT=sys.argv[2]; t0=time.time()
SKIP={'jacks','hook','sing','talk','nod','stand_a','water','dance_simple','tired','help'}     # not used by the village
OUTFITS={'man':{'plain':[],'tunic':['tunic'],'apron':['tunic','apron'],'robe':['robe']},'woman':{'tunic':['tunic'],'skirt':['skirt'],'apron':['skirt','apron'],'robe':['robe']}}
EXTRAS={'man':'cape hat_straw hat_felt hood cap goggles beard beard_long shovel axe hoe hammer staff crook rod bucket lantern sack pack logs basket sheaf plough frog sheet'.split(),
        'woman':'cape hat_straw hat_felt hood cap kerchief goggles bun braid shovel axe hoe hammer staff crook rod bucket lantern sack pack logs basket sheaf plough frog sheet'.split()}
FACE={0:SKIN,1:SHIRT,2:LEGS,3:LEATHER,4:HAIR,5:DARK,6:WHITE}
def dressed(P,b,W,wear,rig):
    """the body as flat-coloured corners: each triangle one region, long sleeves, boots, and legs drawn in under the cloth"""
    J=P.rest; f=b['f']; code=np.array([np.bincount(b['code'][t]).argmax() for t in f]); mid=b['v'][f].mean(1); main=b['j'][f[:,0],0]
    nm=lambda *k:np.isin(main,[P.bones.index(x) for x in k])
    code=np.where((code==2)&(mid[:,1]<J['shinL'][1]*.68),3,code)                                                  # boots
    if rig=='woman': code=np.where(nm('forearmL','forearmR','upperarmL','upperarmR')&(code==0),1,code)             # long sleeves
    code=np.where((code==0)&(mid[:,1]<J['chest'][1])&(np.abs(mid[:,0])<.2),1,code)                                  # no bare belly in the light model
    v=b['v'].copy(); j,w=b['j'],b['w']
    hem={'robe':.14,'skirt':.14,'tunic':J['shinL'][1]+.19}; h=min([hem[k] for k in wear if k in hem],default=9)
    for s in 'LR':
        a,k=J['thigh'+s],J['shin'+s]; u=np.clip((a[1]-v[:,1])/(a[1]-k[1]),0,1.9); axis=a+(k-a)*u[:,None]
        q=(v[:,1]>h)&(v[:,1]<a[1]+.03)&((v[:,0]>0)==(s=='L'))&(np.abs(v[:,0])<.34)&(np.isin(j[:,0],[P.bones.index(x) for x in ('thighL','thighR','shinL','shinR','hips')])); v[q]=axis[q]+(v[q]-axis[q])*.72
    i=f.reshape(-1); cc=np.repeat(np.array([FACE[c] for c in code]),3)
    return dict(v=v[i],n=b['n'][i],code=cc,col=np.ones((len(i),3)),j=j[i],w=w[i],f=np.arange(len(i)).reshape(-1,3))
def join(parts): 
    o=[]; k=0
    for p in parts: o.append(p['f']+k); k+=len(p['v'])
    return dict(f=np.concatenate(o),**{x:np.concatenate([p[x][:,:3] if x in('j','w') else p[x] for p in parts]) for x in ('v','n','code','col','j','w')})
def vbytes(P,m):
    j,w=m['j'][:,:3],m['w'][:,:3]; w=w/w.sum(1,keepdims=True); H=P.bones.index('head'); hw=(w*(j==H)).sum(1)
    q=np.zeros(len(m['v']),dtype=[('p','<f4',3),('n','i1',4),('c','u1',4),('j','u1',4),('w','u1',4)])
    q['p']=m['v']*[-1,1,1]; q['n'][:,:3]=np.round(np.clip(m['n']*[-1,1,1],-1,1)*127)
    q['c'][:,:3]=np.round(np.clip(m['col'],0,1)*255); q['c'][:,3]=m['code']*25
    q['j'][:,:3]=j; wi=np.round(w*255).astype(int); wi[:,0]+=255-wi.sum(1); q['w'][:,:3]=wi; q['w'][:,3]=np.round(hw*255)
    u,inv=np.unique(q,return_inverse=True); f=inv.reshape(-1)[m['f'][:,[0,2,1]]]                                    # mirrored, so turned round
    ok=(f[:,0]!=f[:,1])&(f[:,1]!=f[:,2])&(f[:,0]!=f[:,2]); return u,f[ok].astype('<u2')
head={'rigs':[],'meshes':[]}; blob=b''; posecols=[]; shipped=[]
for rig in ('man','woman'):
    P=Poses(S+'/poses',rig); near,far=body(f'{S}/src/{rig}_mid.glb',P.bones),body(f'{S}/src/{rig}_light.glb',P.bones); W=wardrobe(P,near,rig); Wf=wardrobe(P,near,rig)
    clips=[]; rows=[]; r=0
    for n,k in P.info['clips'].items():
        if n in SKIP: continue
        rows.append(P.m[k['row']:k['row']+k['count']+1]); clips.append(dict(name=n,row=r,count=k['count'],fps=round(k['fps'],3),loop=bool(k['loop']),speed=round(k.get('speed') or 0,3))); r+=k['count']+1
    M=np.concatenate(rows).copy(); M[:,:,0,1]*=-1; M[:,:,0,2]*=-1; M[:,:,1,0]*=-1; M[:,:,2,0]*=-1; M[:,:,0,3]*=-1
    h=P.rest['head']; head['rigs'].append(dict(name=rig,clips=clips,rows=r,headX=float(-h[0]),headY=float(h[1]-.03),headZ=float(h[2]-.01),height=float(near['v'][:,1].max()))); posecols.append(M.reshape(r,-1))
    todo=[(f'{rig}/{o}{l}',join([dressed(P,b,W,wear,rig)]+[W[x] for x in wear])) for o,wear in OUTFITS[rig].items() for l,b in (('',near),('.far',far))]+[(f'{rig}/{x}',W[x]) for x in EXTRAS[rig]]
    for name,m in todo:
        m=dict(m); m['j']=m['j'][:,:3]; m['w']=m['w'][:,:3]; v,f=vbytes(P,m)
        head['meshes'].append(dict(name=name,vstart=len(blob),verts=len(v),istart=len(blob)+v.nbytes,indices=int(f.size))); blob+=v.tobytes()+f.tobytes(); blob+=b'\0'*(-len(blob)%4)
# poses: side by side (man left, woman right), each number counted in small steps from the row above, high and low bytes apart: it squeezes well
R=max(len(p) for p in posecols); T=np.zeros((R,63*4*2),np.float32)
for i,p in enumerate(posecols): T[:len(p),i*252:i*252+252]=p
q=np.round(T*4096).astype(np.int32); assert abs(q).max()<32000,abs(q).max(); d=np.diff(q,axis=0,prepend=0).astype(np.int16).T.reshape(-1); u=d.view(np.uint16)
pose=(u&255).astype(np.uint8).tobytes()+(u>>8).astype(np.uint8).tobytes()
head.update(poseRows=R,poseWidth=126,poseStart=len(blob),step=4096); blob+=pose
j=json.dumps(head,separators=(',',':')).encode(); j+=b' '*(-len(j)%4); data=b'GOAP'+struct.pack('<ii',1,len(j))+j+blob; open(OUT,'wb').write(data)
z=len(zlib.compress(data,6)); print('people.bytes',len(data)//1024,'KB, squeezed',z//1024,'KB (poses',len(zlib.compress(pose,6))//1024,'KB) rows',R,'meshes',len(head['meshes']),'%.0fs'%(time.time()-t0))
for m in head['meshes']: print(m['name'],m['verts'],m['indices']//3,end=' | ')
print()
