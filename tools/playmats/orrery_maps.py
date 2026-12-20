"""Generate seamless slate, shell limestone and oxidised brass material maps."""
from pathlib import Path
from PIL import Image
import numpy as np
dst=Path(__file__).resolve().parents[2]/'client-unity/Assets/Resources/Playmats/orrery3d'
dst.mkdir(exist_ok=True,parents=True)
rng=np.random.default_rng(834)
n=1024
y,x=np.mgrid[:n,:n]/n
def noise(f):
    a=rng.standard_normal((f,f)).astype('f')
    return np.asarray(Image.fromarray(np.pad(a,2,mode='wrap')).resize((n,n),Image.Resampling.BICUBIC,box=(2,2,f+2,f+2)))
def field(f):
    return sum(noise(f*2**i)*.58**i for i in range(7))
def save(name,pix):
    Image.fromarray(np.clip(pix,0,255).astype('uint8')).save(dst/('stone_'+name+'.png'))
for key,col,high in [('slate',[13,30,34],[86,104,108]),('ivory',[84,92,87],[245,224,181]),('gold',[13,72,73],[233,158,64]),('cliff',[26,37,42],[122,109,85])]:
    a=field(5);b=field(11);g=noise(700)
    vein=np.exp(-abs(np.sin((x*2+y)*np.pi+a*.94+b*.18))*29)
    patina=np.clip(.57+a*.13+b*.076+g*.05,0,1)
    if key=='gold':patina=np.clip(patina*1.85-.35,.03,1)
    if key=='ivory':patina=np.clip(patina+.14,0,1)
    color=np.array(col)+(np.array(high)-col)*patina[:,:,None]
    save(key,color+vein[:,:,None]*(-38 if key=='ivory' else 25))
    h=.6*b+a+g*.094-.18*vein
    v=np.stack([(np.roll(h,1,k)-np.roll(h,-1,k))*.52 for k in (1,0)]+[np.ones_like(h)],2)
    save(key+'_normal',127.5+127.5*v/np.linalg.norm(v,axis=2)[:,:,None])

