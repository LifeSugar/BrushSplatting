"""Create a shared, decimated still-life cranium. From project root run python Tools/sculpt.py.
Requires numpy scipy scikit-image fast-simplification. Coordinates are in Unity camera space."""
import numpy as np, fast_simplification as simplify, json
from skimage.measure import marching_cubes
from scipy.ndimage import map_coordinates, label
def blend(a,b,k):
    return np.minimum(a,b)-.25/k*np.maximum(k-np.abs(a-b),0)**2
def cut(a,b,k):return -blend(-a,b,k)
def ell(x,y,z,a,b,c,r,s,t,p=2):
    return ((np.abs((x-a)/r)**p+np.abs((y-b)/s)**p+np.abs((z-c)/t)**p)**(1/p)-1)*np.minimum(r,min(s,t))
def shape(x,y,z):
    u=np.abs(x+.016*np.sin(5*y+z))
    v=y-.023*x
    w=z+.02*x
    def e(*args):return ell(u,v,w,*args)
    a=ell(u*(1-.05*w),v+.12*w,w,0,.39,.14,1.015,.953,1.22,2.18)
    a=blend(a,e(0,.28,-.44,.925,.806,.76),.21)
    a=blend(a,e(0,-.25,.28,.82,.51,.95),.24)
    # Temporal fossae and the zygomatic arch
    a=cut(a,e(1.027,-.16,-.58,.285,.49,.47),.085)
    a=blend(a,e(.846,-.489,-.31,.085,.097,.593),.10)
    a=blend(a,e(.797,-.478,-.86,.207,.211,.26),.085)
    a=blend(a,e(.79,-.287,-.90,.071,.278,.135),.081)
    a=blend(a,e(.51,-.535,-.937,.389,.169,.189),.086)
    a=blend(a,e(.436,-.045+.073*u,-1.045+.24*u*u,.435,.146,.182),.13)
    # Maxilla, orbital rim and bridge
    a=blend(a,e(0,-.55,-.8,.534,.505,.41),.15)
    a=blend(a,e(.273,-.686,-1.018,.166,.234,.162),.09)
    a=blend(a,e(0,-.906,-.843,.45,.24,.421,2.55),.07)
    a=blend(a,e(0,-.29,-1.166,.114,.327,.122),.055)
    a=blend(a,e(0,-.479,-1.235,.104,.156,.11),.053)
    # Back and lateral orbital walls remain closed at three-quarter views.
    a=blend(a,e(.541,-.322,-.65,.342,.365,.394),.045)
    a=cut(a,e(.452,-.301-.066*u,-1.12+.20*u*u,.298,.24,.464,2.42),.034)
    a=cut(a,e(.43,-.303,-.878,.264,.242,.325),.05)
    a=cut(a,e(0,-.641,-1.192,.171-.265*(v.clip(-.91,-.37)+.66),.279,.408),.022)
    a=blend(a,e(0,-.87,-1.193,.026,.053,.052),.008)
    a=cut(a,e(.438,-.845,-1.23,.116,.154,.145),.06)
    a=cut(a,e(.766,-.484,-.01,.142,.31,.321),.018)
    # Vary the worn lengths of the upper teeth on the two sides.
    for i,(xx,zz,yy,r) in enumerate([(.064,-1.212,-1.17,.065),(.181,-1.198,-1.15,.049),(.286,-1.153,-1.16,.053),(.373,-1.063,-1.143,.047),(.407,-.943,-1.134,.05),(.405,-.82,-1.103,.06)]):
        a=blend(a,ell(u+.11*(v+1.17),v,w,xx,yy+.011*np.sin(64*x+2*i),zz,r,.107,.066,3.05),.013)
    # Close the thin lateral joint where the cheek meets the orbital floor.
    a=blend(a,e(.699,-.48,-.684,.164,.186,.213),.04)
    a+=.007*np.sin(x*14+y*6)*np.cos(z*19-y*11)+.004*np.sin(24*x-y*18+z*27)
    return a
step=.019
origin=np.array([-1.2,-1.445,-1.52])
x,y,z=[np.arange(t,1.56,step,dtype='f') for t in origin]
sdf=shape(x[:,None,None],y[None,:,None],z[None,None,:])
lab,n=label(sdf<0)
if n>1:sdf[(lab!=0)&(lab!=np.bincount(lab.ravel())[1:].argmax()+1)]=.01
p,f,_,_=marching_cubes(sdf,0,allow_degenerate=False)
p,f=simplify.simplify(p.astype('d')*step+origin,f,target_count=8000,agg=5)
def d(p):return map_coordinates(sdf,((p-origin)/step).T,order=1,mode='constant',cval=.6)
n=np.stack([d(p+off)-d(p-off) for off in np.eye(3)*.021],axis=-1)
n/=np.maximum(.0001,np.linalg.norm(n,axis=1,keepdims=True))
a,b,c=p[f].transpose(1,0,2)
if np.sum(np.cross(b-a,c-a)*n[f[:,0]])<0:f=f[:,::-1]
x,y,z=p.T
occ=sum(np.clip(1-d(p+n*r)/r,0,1)*wt for r,wt in [(.09,.19),(.22,.36),(.51,.45)])
u=np.abs(x)
pit=np.maximum(np.clip((z+1.12-.25*x*x)*3.9,0,1)*np.clip((.445-np.hypot(u-.44,1.18*(y+.321)))*13,0,1),
    np.clip((z+1.24)*4.8,0,1)*np.clip((.253-np.hypot(x,.71*(y+.65)))*18,0,1))
light=np.clip((1-occ*.94)*(1-pit*.91),0,1)
stain=.52+.23*np.sin(x*9+y*4+np.sin(9*z))*np.cos(y*6-z*5)+.11*np.cos(23*y+7*x)*np.sin(z*22-x*6)+.095*np.sin(x*48+y*23+z*21)
seam=np.exp(-((x-.023*np.sin(y*14)-.033)/.045)**2)*(y>-.04)*(z<-.4)
light*=1-.55*seam
stain+=.64*seam
def vec(arr):return [dict(zip('xyz',row)) for row in np.round(arr.astype('d'),5).tolist()]
with open('Library/Bone.json','w') as out:
    json.dump(dict(positions=vec(p),normals=vec(n),triangles=f.flatten().tolist(),uv=vec(np.stack([light,stain.clip(0,1)],axis=1))),out)
print(len(p),'vertices',len(f),'triangles',p.min(axis=0),p.max(axis=0))

