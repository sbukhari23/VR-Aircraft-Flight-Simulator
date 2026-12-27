"""Fits the pilot's glove (Runtime/XR/PilotGlove.cs) to the stick and throttle grips of both jets.

  python fit_hand.py grips.txt <index 0..3> <right|left> out.json

grips.txt: triangles of each grip in aircraft axes from its grab point (written by the Editor script in the project log).
Hand axes: +Z fingers, +Y thumb side, palm towards -X (right hand). A left hand is solved as a right one on a mirrored grip.
The palm is laid on the grip, then every finger is bent until it rests on the surface without going in.
"""
import sys, json, numpy as np

KNUCKLE = np.array([[.027,.030,.030],[.028,.010,.034],[.027,-.010,.030],[.025,-.028,.022],[.020,.020,-.046]])
LENGTH  = np.array([[.040,.023,.016],[.044,.027,.017],[.041,.025,.017],[.033,.019,.015],[.042,.031,.022]])
RADIUS  = np.array([[.0110,.0102,.0094,.0086],[.0113,.0105,.0097,.0088],[.0108,.0100,.0092,.0084],[.0100,.0090,.0083,.0076],[.0150,.0128,.0114,.0098]])

rad = np.radians
def Rx(a): c,s=np.cos(rad(a)),np.sin(rad(a)); return np.array([[1,0,0],[0,c,-s],[0,s,c]])
def Ry(a): c,s=np.cos(rad(a)),np.sin(rad(a)); return np.array([[c,0,s],[0,1,0],[-s,0,c]])
def Rz(a): c,s=np.cos(rad(a)),np.sin(rad(a)); return np.array([[c,-s,0],[s,c,0],[0,0,1]])

def chain(f, q):
    """joint positions (4 points) for angles q: fingers (spread, a, b, c), thumb (A, B, roll, b, c)"""
    R = Rx(-q[0]) @ Ry(-q[1]) if f < 4 else Ry(-q[0]) @ Rx(-q[1]) @ Rz(q[2])
    p = [KNUCKLE[f]]; bends = (q[2], q[3]) if f < 4 else (q[3], q[4])
    for i in range(3):
        if i: R = R @ Ry(-bends[i-1])
        p.append(p[-1] + R @ np.array([0,0,LENGTH[f][i]]))
    return np.array(p)

def samples(f, q):
    p = chain(f, q); out=[]; r=[]
    for i in range(3):
        for t in (.12,.37,.62,.87):
            out.append(p[i]*(1-t)+p[i+1]*t); r.append(RADIUS[f][i]*(1-t)+RADIUS[f][i+1]*t)
    out.append(p[3]); r.append(RADIUS[f][3]); return np.array(out), np.array(r)

def load(path):
    cur=None; P={}
    for l in open(path):
        a=l.split()
        if a[0]=="M": cur=(a[1],a[2]); P.setdefault(cur,[])
        else: P[cur].append(np.array(list(map(float,a[2:]))).reshape(3,3))
    return [(k,np.array(v)) for k,v in P.items()]

def signed(pts, T):
    a,b,c=T[:,0],T[:,1],T[:,2]; out=np.empty(len(pts))
    ab,ac,bc=b-a,c-a,c-b; n=np.cross(ab,ac); nn=(n*n).sum(1); ok=nn>1e-16; a,b,c,ab,ac,bc,n,nn=[x[ok] for x in (a,b,c,ab,ac,bc,n,nn)]
    def seg(p,o,d): t=np.clip(((p[:,None]-o)*d).sum(2)/np.maximum((d*d).sum(1),1e-16),0,1); return (((p[:,None]-o)-t[...,None]*d)**2).sum(2)
    for s in range(0,len(pts),1500):
        p=pts[s:s+1500]; pa,pb,pc=a-p[:,None],b-p[:,None],c-p[:,None]
        d=np.minimum(np.minimum(seg(p,a,ab),seg(p,a,ac)),seg(p,b,bc))
        w=-(pa*n).sum(2); i=(np.cross(ab,-pa)*n).sum(2)>=0; j=(np.cross(bc,-pb)*n).sum(2)>=0; k=(np.cross(-ac,-pc)*n).sum(2)>=0
        d=np.where(i&j&k,w*w/nn,d)
        la,lb,lc=[np.sqrt((x*x).sum(2)) for x in (pa,pb,pc)]
        wind=(2*np.arctan2((pa*np.cross(pb,pc)).sum(2),la*lb*lc+(pa*pb).sum(2)*lc+(pb*pc).sum(2)*la+(pc*pa).sum(2)*lb)).sum(1)/(4*np.pi)
        out[s:s+1500]=np.sqrt(d.min(1))*np.where(np.abs(wind)>.5,-1,1)
    return out

class Field:
    H=.004
    def __init__(s,T):
        s.o=T.reshape(-1,3).min(0)-.02; s.n=np.ceil((T.reshape(-1,3).max(0)+.02-s.o)/s.H).astype(int)+1
        g=np.stack(np.meshgrid(*[np.arange(k) for k in s.n],indexing="ij"),-1).reshape(-1,3)*s.H+s.o; s.v=signed(g.astype(np.float32),T.astype(np.float32)).astype(float).reshape(s.n)
    def mirror(s): s.o=s.o.copy(); s.o[0]=-(s.o[0]+(s.n[0]-1)*s.H); s.v=s.v[::-1]; return s
    def __call__(s,p):
        u=(p-s.o)/s.H; q=np.clip(u,0,s.n-1.001); far=np.linalg.norm(u-q,axis=-1)*s.H; i=q.astype(int); f=q-i; r=0
        for x in (0,1):
            for y in (0,1):
                for z in (0,1): r=r+s.v[i[...,0]+x,i[...,1]+y,i[...,2]+z]*np.abs(1-x-f[...,0])*np.abs(1-y-f[...,1])*np.abs(1-z-f[...,2])
        return r+far

def minimise(cost, q0, lo, hi, rng, n=2600):
    best=np.array(q0,float); c=cost(best); step=(hi-lo)*.30
    for k in range(n):
        s=step*(1-k/n)**1.5+.4; m=rng.random(len(best))<.6; q=np.clip(best+rng.normal(size=len(best))*s*m,lo,hi); v=cost(q)
        if v<c: best,c=q,v
    return best,c

if __name__=="__main__":
    (jet,part),T=load(sys.argv[1])[int(sys.argv[2])]; left=sys.argv[3]=="left"
    import os, pickle; cache=sys.argv[1]+f".{sys.argv[2]}.field"
    if os.path.exists(cache) and os.path.getmtime(cache)>os.path.getmtime(sys.argv[1]): F=pickle.load(open(cache,"rb"))
    else: F=Field(T); pickle.dump(F,open(cache,"wb"))
    if sys.argv[3]=="field": sys.exit()
    if left: T=T*np.array([-1,1,1]); F.mirror()
    rng=np.random.default_rng(4); stick="Stick" in part
    # turn of the hand, place along the grip, where the thumb and the index finger should rest (aircraft axes from the grab point)
    if stick: R=Ry(22)@Rx(-17)@Rz(4); at=np.array([0,-.062,-.004]); thumb=np.array([-.024,.016,.006]); index=np.array([0,-.036,.038])
    else:     R=Rx(-16)@Rz(82) ; at=np.array([.0,0,-.022]); thumb=None; index=None
    n=R@np.array([1,0,0])                                                             # out of the palm's back
    yy,zz=np.meshgrid(np.linspace(-.034,.030,7),np.linspace(-.048,.026,7)); pad=np.stack([np.full(yy.size,.0135),yy.ravel(),zz.ravel()],1)
    best=.10                                                                          # lower the palm until three spots of it touch
    while best>-.03 and np.sort(F(at+n*best+pad@R.T))[2]>.0005: best-=.0005
    O=at+n*best; world=lambda p: O+p@R.T
    res=[]; solid=[]
    prior=[[2,35,45,30],[0,45,50,32],[-2,48,52,34],[-6,50,52,34]] if stick else [[3,20,40,28],[0,20,42,28],[-3,22,42,28],[-8,24,40,26]]
    for f in range(4):
        p0=np.array(prior[f],float); lo=np.array([-12,-8,0,0]); hi=np.array([12,85,92,48 if stick else 62])
        def cost(q):
            s,r=samples(f,q); w=world(s); d=F(w)-r; pen=np.minimum(d-.0004,0); near=np.maximum(d[4:],0)
            c=4e6*(pen**2).sum()+ (near**2*np.array([.5,.7,.7,.5,1,1.2,1.2,1.2,9])*1e4).sum()*6 + ((q-p0)**2*np.array([.02,.0006,.0006,.0006])).sum()+.004*(q[3]-.62*q[2])**2*1.2
            if index is not None and f==0: c+=2.5e3*max(np.linalg.norm(w[-1]-index)-r[-1],0)**2*40
            for a,ra in solid: 
                g=np.linalg.norm(s[:,None]-a[None],axis=2)-(r[:,None]+ra[None])*.93; c+=8e5*(np.minimum(g,0)**2).sum()
            return c
        q,c=min((minimise(cost,p0+rng.normal(size=4)*8*(k>0),lo,hi,rng) for k in range(4)),key=lambda x:x[1]); solid.append(samples(f,q))
        s,r=samples(f,q); d=F(world(s))-r; res.append([round(float(x),1) for x in q]); print("finger",f,res[-1],"deepest %.1f mm, tip gap %.1f mm"%(d.min()*1000,d[-1]*1000))
    lo=np.array([-25,-15,-90,-10,-12]); hi=np.array([75,75,90,55,70]); p0=np.array([20,30,20,18,20] if stick else [30,15,0,15,20],float)
    if not stick:       # beside the inner lever, at its switches
        side=T.reshape(-1,3)[:,0].min(); thumb=np.array([side,.002,.012])
    def cost(q):
        s,r=samples(4,q); w=world(s); d=(F(w)-r)[2:]; c=4e6*(np.minimum(d-.0004,0)**2).sum()+3e4*(np.maximum(d[-3:],0)**2).sum()*4+((q-p0)**2*np.array([.0012,.0012,.0004,.0012,.0012])).sum()
        c+=(2.5e5 if stick else 6e4)*max(np.linalg.norm(w[-1]-thumb)-r[-1],0)**2
        for a,ra in solid:
            g=np.linalg.norm(s[4:,None]-a[None],axis=2)-(r[4:,None]+ra[None])*.95; c+=8e5*(np.minimum(g,0)**2).sum()
        return c
    q,c=min((minimise(cost,p0+rng.normal(size=5)*20*(k>0),lo,hi,rng,4000) for k in range(3)),key=lambda x:x[1]); s,r=samples(4,q); d=F(world(s))-r
    print("thumb",np.round(q,1),"deepest %.1f mm, tip gap %.1f mm, off target %.1f mm"%(d[2:].min()*1000,d[-1]*1000,(np.linalg.norm(world(s)[-1]-thumb)-r[-1])*1000)); res.append([round(float(x),1) for x in q])
    pd=F(world(pad)); print("palm gap min %.1f median %.1f mm"%(pd.min()*1000,np.median(pd)*1000))
    if left: O=O*np.array([-1,1,1])
    t=np.sqrt(max(1+np.trace(R),1e-9))/2; quat=[(R[2,1]-R[1,2])/4/t,(R[0,2]-R[2,0])/4/t,(R[1,0]-R[0,1])/4/t,t]
    if left: quat=[quat[0],-quat[1],-quat[2],quat[3]]
    json.dump(dict(rotation=[round(float(x),5) for x in quat],jet=jet,part=part,hand=sys.argv[3],offset=[round(float(x),4) for x in O],fingers=[x for f in res for x in f]),open(sys.argv[4],"w")); print(jet,part,sys.argv[3],"offset",np.round(O,4))
