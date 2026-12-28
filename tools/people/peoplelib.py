import json, lzma, struct, numpy as np
from PIL import Image
CT={5120:np.int8,5121:np.uint8,5122:np.int16,5123:np.uint16,5125:np.uint32,5126:np.float32}
NC={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4,'MAT4':16}
def glb(path):
    b=open(path,'rb').read(); n=struct.unpack('<I',b[12:16])[0]; j=json.loads(b[20:20+n]); o=20+n
    m=struct.unpack('<I',b[o:o+4])[0]; blob=b[o+8:o+8+m]
    def acc(i):
        a=j['accessors'][i]; v=j['bufferViews'][a['bufferView']]; t=CT[a['componentType']]; c=NC[a['type']]
        off=v.get('byteOffset',0)+a.get('byteOffset',0); st=v.get('byteStride',0) or np.dtype(t).itemsize*c
        raw=np.frombuffer(blob,np.uint8,count=st*(a['count']-1)+np.dtype(t).itemsize*c,offset=off)
        idx=np.arange(a['count'])[:,None]*st+np.arange(np.dtype(t).itemsize*c)[None,:]
        r=raw[idx].copy().view(t).reshape(a['count'],c)
        if a.get('normalized'): r=r.astype(np.float32)/np.iinfo(t).max
        return r
    return j,acc
def body(path,bones):
    """vertices, normals, triangles, region codes, bone ids and weights (in the order of `bones`), in glTF axes"""
    j,acc=glb(path)
    node=[n for n in j['nodes'] if 'mesh' in n and 'skin' in n][0]
    prim=max(j['meshes'][node['mesh']]['primitives'],key=lambda p:j['accessors'][p['indices']]['count'])
    A=prim['attributes']; v=acc(A['POSITION']).astype(float); nrm=acc(A['NORMAL']).astype(float)
    col=acc(A['COLOR_0']).astype(float); 
    if col.max()>1.5: col/=65535. if col.max()>300 else 255.
    names=[j['nodes'][k]['name'] for k in j['skins'][node['skin']]['joints']]
    m=np.array([bones.index(x) for x in names])
    ji=m[acc(A['JOINTS_0']).astype(int)]; w=acc(A['WEIGHTS_0']).astype(float)
    f=acc(prim['indices']).reshape(-1,3).astype(int)
    code=(col[:,0]>.5)*1+(col[:,1]>.5)*2+(col[:,2]>.5)*4
    return dict(v=v,n=nrm,f=f,code=code.astype(int),j=ji,w=w/w.sum(1,keepdims=True))
class Poses:
    def __init__(s,d,rig):
        s.info=json.load(open(f'{d}/{rig}_poses.json')); s.bones=s.info['bones']; nb=len(s.bones)
        s.m=np.frombuffer(lzma.decompress(open(f'{d}/{rig}_poses.bin.xz','rb').read()),np.float32).reshape(s.info['rows'],nb,3,4).astype(float)
        s.rest={k:np.array(v) for k,v in s.info['rest'].items()}
    def at(s,clip,u):
        c=s.info['clips'][clip]; x=c['row']+u*c['count']; i=int(x); i=min(i,c['row']+c['count']-1); f=x-i
        return s.m[i]*(1-f)+s.m[i+1]*f
def skin(b,M):
    T=(M[b['j']]*b['w'][:,:,None,None]).sum(1)
    v=np.einsum('nij,nj->ni',T[:,:,:3],b['v'])+T[:,:,3]; n=np.einsum('nij,nj->ni',T[:,:,:3],b['n'])
    return v,n/np.maximum(1e-9,np.linalg.norm(n,axis=1,keepdims=True))
def render(parts,size=(420,560),yaw=30,pitch=8,center=(0,.9,0),span=2.1,bg=(118,150,96)):
    """parts: list of (v,f,colour per triangle 0..1). A flat-shaded picture, camera looking from +z turned by yaw."""
    W,H=size; img=np.zeros((H,W,3))+np.array(bg)/255.; zb=np.full((H,W),1e9)
    a,b=np.radians(yaw),np.radians(pitch)
    R=np.array([[np.cos(a),0,-np.sin(a)],[0,1,0],[np.sin(a),0,np.cos(a)]]); P=np.array([[1,0,0],[0,np.cos(b),-np.sin(b)],[0,np.sin(b),np.cos(b)]]); R=P@R
    L=np.array([.45,.75,.5]); L/=np.linalg.norm(L); k=H/span
    for v,f,c in parts:
        q=(v-np.array(center))@R.T; x=W/2+q[:,0]*k; y=H/2-q[:,1]*k; z=-q[:,2]
        n=np.cross(q[f[:,1]]-q[f[:,0]],q[f[:,2]]-q[f[:,0]]); ln=np.linalg.norm(n,axis=1); n/=np.maximum(ln,1e-12)[:,None]
        sh=.55+.55*np.clip(n@L,0,1)+.12*n[:,1]
        for t in range(len(f)):
            if n[t,2]<=0 or ln[t]<1e-12: continue
            i=f[t]; X=x[i];Y=y[i]; x0,x1=int(max(0,X.min())),int(min(W-1,X.max()+1)); y0,y1=int(max(0,Y.min())),int(min(H-1,Y.max()+1))
            if x1<x0 or y1<y0: continue
            gx,gy=np.meshgrid(np.arange(x0,x1+1)+.5,np.arange(y0,y1+1)+.5)
            d=(Y[1]-Y[2])*(X[0]-X[2])+(X[2]-X[1])*(Y[0]-Y[2])
            if abs(d)<1e-9: continue
            u=((Y[1]-Y[2])*(gx-X[2])+(X[2]-X[1])*(gy-Y[2]))/d; w=((Y[2]-Y[0])*(gx-X[2])+(X[0]-X[2])*(gy-Y[2]))/d; s=1-u-w
            zz=u*z[i[0]]+w*z[i[1]]+s*z[i[2]]; ok=(u>=-1e-6)&(w>=-1e-6)&(s>=-1e-6)&(zz<zb[y0:y1+1,x0:x1+1])
            if ok.any():
                zb[y0:y1+1,x0:x1+1][ok]=zz[ok]; img[y0:y1+1,x0:x1+1][ok]=np.clip(c[t]*sh[t],0,1)
    return Image.fromarray((np.clip(img,0,1)*255).astype(np.uint8))
REG={0:(.91,.72,.57),1:(.49,.31,.56),2:(.36,.30,.26),3:(.25,.18,.13),4:(.35,.23,.13),5:(.12,.1,.1),6:(.95,.95,.92)}
