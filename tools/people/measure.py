import sys; sys.path.insert(0,sys.argv[1]); from peoplelib import *
S=sys.argv[1]
for rig in ('man','woman'):
    P=Poses(S+'/poses',rig); b=body(f'{S}/src/{rig}_mid.glb',P.bones); H=P.bones.index('head')
    wh=(b['w']*(b['j']==H)).sum(1); V=b['v']
    for nm,sel in (('head all',wh>.6),('skin head',(wh>.6)&(b['code']==0)),('hair',b['code']==4),('eyes',b['code']>=5)):
        q=V[sel]; print(rig,nm,len(q),'min',q.min(0).round(3),'max',q.max(0).round(3))
    for y in np.arange(1.40,1.80,.04):
        q=V[(wh>.3)&(abs(V[:,1]-y)<.025)]
        if len(q): print('   y%.2f x+-%.3f z %.3f..%.3f'%(y,abs(q[:,0]).max(),q[:,2].min(),q[:,2].max()),end='')
    print()
    d=P.rest['handR']-P.rest['forearmR']; d/=np.linalg.norm(d); palm=P.rest['handR']+d*.085; dl=P.rest['handL']-P.rest['forearmL']; dl/=np.linalg.norm(dl); pl=P.rest['handL']+dl*.085
    for clip in ('plough','walk_carry','sheaf','bucket'):
        if clip not in P.info['clips']: continue
        k=P.info['clips'][clip]; R=[];L=[]
        for r in range(k['row'],k['row']+k['count']):
            A,B=P.m[r,P.bones.index('handR')],P.m[r,P.bones.index('handL')]; R.append(A[:,:3]@palm+A[:,3]); L.append(B[:,:3]@pl+B[:,3])
        R=np.array(R);L=np.array(L); print('  ',clip,'right',R.mean(0).round(2),'+-',R.std(0).round(2),'left',L.mean(0).round(2),'+-',L.std(0).round(2))
    print(' '.join(f"{n}:{c['count']}@{c['fps']:g}{'L' if c['loop'] else ''}{'/%.2f'%c['speed'] if c.get('speed') else ''}" for n,c in P.info['clips'].items()))
