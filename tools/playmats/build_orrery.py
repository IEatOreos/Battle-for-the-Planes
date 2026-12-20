"""Blender 5.2 background mode. Run orrery_maps.py first, then blender -b -P build_orrery.py -- 1920 12."""
import bpy,sys,random,json,os
from pathlib import Path
from mathutils import Vector as V,Quaternion as Q
from math import *
root=Path(__file__).resolve().parents[2]
dest=root/'client-unity/Assets/Resources/Playmats/orrery3d'
out=root/'OrreryPreview/Astrolabe'
out.mkdir(exist_ok=True,parents=True)
args=sys.argv[sys.argv.index('--')+1:]
W,S=map(int,args[:2])
bpy.ops.wm.read_factory_settings(use_empty=True)
random.seed(746)
rand=random.uniform
scene=bpy.context.scene
Z=V((0,0,1));X=V((1,0,0));Y=V((0,1,0))
batches={};pivots={}
def radial(a):return V((cos(a),sin(a),0))
def mesh(k,verts,faces,smooth=True):
    vs,fs,sm=batches.setdefault(k,([],[],[]))
    n=len(vs);vs.extend(verts)
    fs.extend(tuple(n+i for i in f) for f in faces)
    sm.extend([smooth]*len(faces))
def loft(k,rings,closed=False,smooth=True):
    n=len(rings[0]);m=len(rings)
    faces=[]
    for i in range(m if closed else m-1):
        u=i*n;v=((i+1)%m)*n
        for j in range(n):
            l=(j+1)%n
            faces.append((u+j,u+l,v+l,v+j))
    if not closed:faces.extend([tuple(reversed(range(n))),tuple(range(n*(m-1),m*n))])
    mesh(k,[v for ring in rings for v in ring],faces,smooth)
def ball(k,c,r,axes=(X,Y,Z),n=12):
    a,b,d=axes
    if isinstance(r,(float,int)):r=(r,r,r)
    rings=[]
    for j in range(n//2+1):
        t=(pi-.002)*(j/(n//2)-.5)
        rings.append([V(c)+r[2]*sin(t)*d+cos(t)*(a*r[0]*cos(i*tau/n)+b*r[1]*sin(i*tau/n)) for i in range(n)])
    loft(k,rings)
def path(pts,res=5):
    p=[V(x) for x in pts];p=[p[0]]+p+[p[-1]]
    o=[]
    for a,b,c,d in zip(p,p[1:],p[2:],p[3:]):
        for i in range(res):
            t=i/res
            o.append(.5*(2*b+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(3*(b-c)+d-a)*t**3))
    return o+[p[-1]]
def tube(k,pts,r,n=8,sub=1):
    pts=path(pts,sub)
    rings=[];u=None
    for i,c in enumerate(pts):
        d=(pts[min(i+1,len(pts)-1)]-pts[max(i-1,0)]).normalized()
        u=d.orthogonal().normalized() if u is None else (u-d*u.dot(d)).normalized()
        v=d.cross(u);t=i/(len(pts)-1)
        radius=r(t) if callable(r) else r
        rings.append([c+radius*(u*cos(j*tau/n)+v*sin(j*tau/n)) for j in range(n)])
    loft(k,rings)
def ring(k,c,r,b,axis=Z,n=96,m=8):
    u=axis.orthogonal().normalized();v=axis.cross(u)
    rows=[]
    for i in range(n):
        d=u*cos(i*tau/n)+v*sin(i*tau/n)
        rows.append([V(c)+d*(r+b*cos(j*tau/m))+axis*(b*sin(j*tau/m)) for j in range(m)])
    loft(k,rows,True)
def block(k,points,z,h,bev=.012):
    p=[V((x,y,0)) for x,y,*_ in points];c=sum(p,V())/len(p)
    rows=[]
    for ht,b in [(z,bev),(z+bev,0),(z+h-bev,0),(z+h,bev)]:
        rows.append([v+(c-v).normalized()*b+Z*ht for v in p])
    loft(k,rows,False,False)
def box(k,x,y,z,w,l,h,b=.014):
    block(k,[(x+i*w/2,y+j*l/2) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]],z,h,b)
def arc(k,c,a,b,r,R,z,h,steps=4,bev=.01):
    outer=[c+radial(a+(b-a)*i/steps)*R for i in range(steps+1)]
    inner=[c+radial(a+(b-a)*i/steps)*r for i in range(steps+1)]
    block(k,outer+inner[::-1],z,h,bev)
def star(c,r,k='Brass'):
    for i in range(8):
        a=i*pi/4;d=radial(a);v=Z.cross(d);l=r*(1 if i%2==0 else .6)
        mesh(k,[c,c+d*r*.18-v*r*.072,c+d*l,c+d*r*.18+v*r*.072,c+d*r*.17+Z*.022],[(0,1,4),(1,2,4),(2,3,4),(3,0,4)],False)
# Cut basalt foundation and a radial slate court.
O=V((0,0,0))
box('Floor',0,0,-.95,17.6,12,.38)
# One continuous mapped surface. A shallow relief follows the mineral layers.
import numpy as np
img=bpy.data.images.load(str(dest/'stone_court.png'),check_existing=True)
w,h=img.size
pixels=np.empty(w*h*4,dtype=np.float32)
img.pixels.foreach_get(pixels)
rgb=pixels.reshape(h,w,4)[:,:,:3]
gray=rgb@np.array([.27,.6,.13],dtype=np.float32)
def soften(a,n):
    for i in range(n):
        a=(np.roll(a,1,0)+np.roll(a,-1,0)+np.roll(a,1,1)+np.roll(a,-1,1)+a*4)/8
    return a
base=soften(gray,12)
height=soften(gray,1)*.53+(gray-base)*.16
dy,dx=np.gradient(height)
vec=np.stack((-dx*5,-dy*5,np.ones_like(dx)),axis=2)
vec/=np.linalg.norm(vec,axis=2)[:,:,None]
def field(name,data):
    layer=bpy.data.images.new(name,width=w,height=h,alpha=True)
    layer.colorspace_settings.name='Non-Color'
    layer.pixels.foreach_set(data.astype('f').ravel())
    layer.alpha_mode='CHANNEL_PACKED'
    layer.filepath_raw=str(dest/('stone_court_'+name+'.png'))
    layer.file_format='PNG'
    layer.save()
field('normal',np.dstack((.5+.5*vec,np.ones_like(gray))))
metal=np.clip((rgb[:,:,0]-rgb[:,:,2]-.014)*4,0,1)
shine=np.clip(.31+.45*metal+.48*base+1.3*(gray-base),.22,.77)
field('gilt',np.dstack((metal,metal,metal,np.ones_like(gray))))
field('finish',np.dstack((metal*.72,1-shine,np.zeros_like(gray),shine)))
N=176
verts=[]
for j in range(N+1):
    for i in range(N+1):
        u=i/N;v=j/N
        verts.append(V(((u-.5)*12,(v-.5)*12,float(base[int(v*(h-1)),int(u*(w-1))])*.032-.01)))
faces=[]
for j in range(N):
    for i in range(N):
        a=j*(N+1)+i
        faces.append((a,a+1,a+N+2,a+N+1))
mesh('Slate',verts,faces)
box('Rim',0,0,-.73,11.99,11.99,.705)
# A short tidal landing with worn treads, low coping and open water.
for side in (-1,1):
    for j in range(20):
        y=(j-9.5)*.60
        if side==1 and abs(y)<1.8:continue
        x=side*(6.18+.08*sin(y*2)+rand(-.045,.045))
        box('Rim',x,y,-.88,.61,.594,rand(.92,1.015),.04)
        for l in range(3):
            ball('Rocks',(x+side*rand(.21,1.52),y+rand(-.32,.32),-.50),(rand(.12,.44),rand(.17,.41),rand(.12,.39)),n=7)
for i in range(8):
    x=6.115+i*.239
    for sign in (-1,1):
        box('Steps',x,sign*.89,-.73,.236,1.77,.732-i*.047,.021)
        box('Rim',x,sign*1.913,-.73,.236,.252,.851-i*.047,.021)
# Nested armillary instrument. Each carrier has a pair of trunnions on the line
# shared by its plane and the next one, so every ring can turn without detaching.
C=V((-6.10,0,1.89))
foot=V((C.x,C.y,0))
def lathe(k,c,axis,profile,n=96):
    axis=axis.normalized()
    u=axis.orthogonal().normalized();v=axis.cross(u)
    rows=[]
    for r,h in profile:
        rows.append([c+h*axis+r*(u*cos(i*tau/n)+v*sin(i*tau/n)) for i in range(n)])
    loft(k,rows,True,False)
def bezel(k,c,axis,r,R,z,h,b=.006,n=96):
    lathe(k,c,axis,[(r+b,z),(R-b,z),(R,z+b),(R,z+h-b),(R-b,z+h),(r+b,z+h),(r,z+h-b),(r,z+b)],n)
def rose(k,c,u,v,r):
    # individually faceted points catch different highlights as the carrier turns
    norm=u.cross(v).normalized()
    face=[]
    for i in range(16):
        a=tau*i/16
        face.append(c+(u*cos(a)+v*sin(a))*r*(.22 if i%2 else (.61 if i%4 else 1)))
    mesh(k,face+[c+norm*r*.21],[(i,(i+1)%16,16) for i in range(16)],False)
def bead(k,c,d,r):
    u=d.orthogonal().normalized()
    ball(k,c,(r,r,r*.60),(u,d.cross(u),d),10)
def arm(k,pts,r):
    tube(k,pts,lambda t:r*(1+.4*cos(pi*2*t)),12,7)
# Recessed enamel dial with stepped gilt rims, luminous wells and fine gearing.
tube('Rim',[foot-Z*.69,foot+Z*.113],1.62,96)
bezel('Bronze',foot,Z,.12,1.55,.105,.083,.009)
bezel('Enamel',foot,Z,.11,1.45,.172,.043)
for r in [.27,.41,.72,.84,1.18,1.39,1.48,1.556]:
    ring('Gilt',foot+Z*.217,r,.014 if r!=1.48 else .027,Z,112,6)
tube('Bronze',[foot+.107*Z,foot+.222*Z],.145,32)
rose('Gilt',foot+.223*Z,X,Y,.228)
ring('Gilt',foot+.22*Z,.119,.012,Z,36,6)
bead('Opal',foot+Z*.255,Z,.055)
bezel('Opal',foot,Z,.283,.306,.213,.01,.003)
for i in range(64):
    a=tau*i/64; d=radial(a)
    arc('Brass',foot,a-.025,a+.025,1.492,1.61,.139,.065,2,.009)
    tube('Gilt',[foot+Z*.22+d*1.215,foot+Z*.22+d*(1.36 if i%4==0 else 1.28)],.009,5)
    if i%4==0:
        rose('Gilt',foot+Z*.218+d*1.016,d,Z.cross(d),.115)
        tube('Gilt',[foot+Z*.216+d*.36,foot+Z*.216+d*.705],.009,5)
        bead('Gilt',foot+Z*.207+d*1.435,Z,.024)
    if i%8==0:
        bead('Opal',foot+Z*.225+d*.78,Z,.041)
for i in range(8):
    a=tau*i/8
    arc('Bronze',foot,a+.022,a+pi/4-.022,1.61,1.687,-.17,.295,10,.022)
# A glass globe above a dark jade, gold-flecked inner sphere.
ball('Core',C,.494,n=72)
ball('Crystal',C,.528,n=72)
rng=random.Random(72)
for i in range(130):
    phi=rng.uniform(-1,1)
    d=radial(rng.random()*tau)*sqrt(1-phi*phi)+Z*phi
    ball('Gleam',C+d*.50,rng.uniform(.0018,.0068),n=6)
# The sky-band's broad face sits on the outer circumference, edged by rounded rails.
axes=[];radii=[.699,.942,1.226,1.518]
for j,(angle,tilt,width,thick) in enumerate([(1.60,1.41,.041,.026),(1.33,.76,.098,.041),(.15,1.115,.335,.055),(-.64,-.62,.089,.051)]):
    r=radii[j];k='Orbit'+str(j)
    u=radial(angle);axis=Q(u,tilt)@Z;v=axis.cross(u)
    axes.append(axis)
    gold=k+'_Gilt';bronze=k+'_Bronze';blue=k+'_Enamel';opal=k+'_Opal'
    hw=width/2;ht=thick/2
    bezel(bronze,C,axis,r-ht,r+ht,-hw,width,min(.009,ht*.5),128)
    for s in [-1,1]:
        ring(gold,C+axis*(hw-.003),r+ht,.012 if j==2 else .008,axis,128,6)
        ring(gold,C+axis*(hw-.003),r-ht,.007,axis,112,5)
    if j==2:
        # Blue enamel, chased borders, appliqué suns and cabochons.
        bezel(blue,C,axis,r+ht-.002,r+ht+.005,-hw+.016,width-.032,.002,128)
        bezel(blue,C,axis,r-ht-.005,r-ht+.002,-hw+.016,width-.032,.002,128)
        for s in [-1,1]:
            ring(gold,C+axis*s*.126,r-ht-.005,.004,axis,128,5)
            ring(gold,C+axis*s*.126,r+ht+.005,.004,axis,128,5)
        for i in range(32):
            a=i*tau/32
            d=u*cos(a)+v*sin(a);e=axis.cross(d)
            inner=C+d*(r-ht-.007)
            if i%2==0:
                rose(gold,inner,-e,axis,.14)
                bead(gold,inner-d*.019,-d,.026)
            else:
                ring(gold,inner,.039,.006,-d,16,6)
                bead(opal,inner,-d,.031)
            at=C+d*(r+ht+.007)
            if i%2==0:
                rose(gold,at,e,axis,.136)
                bead(gold,at+d*.019,d,.025)
            else:
                ring(gold,at,.039,.006,d,16,6)
                bead(opal,at,d,.031)
            for s in [-1,1]:
                bead(gold,at+axis*.142*s,d,.009)
    else:
        # A mirrored scale on the inside is visible through the instrument.
        if j>0:
            bezel(blue,C,axis,r-ht-.005,r-ht+.002,-hw+.009,width-.018,.002,112)
            for i in range(48):
                a=tau*i/48
                d=u*cos(a)+v*sin(a);pt=C+d*(r-ht-.007)
                if i%4==0:bead(gold,pt,-d,.026)
                else:tube(gold,[pt-axis*hw*.54,pt+axis*hw*.54],.004,5)
        # Alternating divisions on the curved face and the narrow sidewalls.
        divs=[48,84,0,96][j]
        for i in range(divs):
            a=tau*i/divs
            d=u*cos(a)+v*sin(a);e=axis.cross(d);pt=C+d*(r+ht)
            if i%6==0 and j!=0:
                bead(gold,pt,d,.03)
                bead(blue,pt+d*.018,d,.016)
            else:
                f=.76 if i%2==0 else .36
                tube(gold,[pt-axis*hw*f,pt+axis*hw*f],.0045,5)
            if i%12==0 and j>0:
                bead(gold,C+d*r+axis*hw,axis,.021)
    if j==1:
        # Offset planet, supported on a spindle.
        d=u*cos(3.8)+v*sin(3.8)
        tube(gold,[C+d*r,C+d*r+axis*.20],.016)
        ball(blue,C+d*r+axis*.175,.086,n=18)
        ring(gold,C+d*r+axis*.175,.086,.008,axis,32,6)
# Bearing origins also supply rotation axes to the Unity rig.
for j in range(4):
    axis=axes[j]
    d=axis.cross(axes[j+1] if j<3 else Z).normalized()
    r=radii[j];t=radii[j+1] if j<3 else 1.72
    k='Orbit'+str(j)
    for sign in [-1,1]:
        a=d*sign
        cap=C+a*r
        tube(k+'_Bronze',[cap,C+a*t],.031,12)
        for f in (.036,.073,t-r-.054):
            bezel(k+'_Gilt',cap,a,.024,.049,f,.022,.004,18)
        ball(k+'_Gilt',cap,.081,n=16)
        ring(k+'_Bronze',cap,.079,.007,a,24,6)
        if sign==1:
            bead(k+'_Pin',cap+a*.078,a,.036)
        else:bead(k+'_Opal',cap+a*.078,a,.036)
        if j==3:
            end=C+a*t
            # Twin swept feet rise out of the stone, each capped by a jeweled bearing.
            for s in [-1,1]:
                tangent=Z.cross(a)*s
                pts=[foot+a*1.36+tangent*.47+Z*.17,foot+a*1.608+tangent*.35+Z*.54,
                     foot+a*1.735+tangent*.15+Z*1.21,end]
                arm('Bronze',pts,.069)
                arm('Gilt',[q+a*.067 for q in pts],.014)
                tube('Brass',[pts[0]-Z*.03,pts[0]+Z*.21],.126,16)
                ring('Gilt',pts[0]+Z*.174,.121,.016,Z,24,6)
            bezel('Brass',end,a,.031,.168,-.064,.14,.016,40)
            ring('Gilt',end+a*.087,.137,.018,a,32,7)
            bead('Opal',end+a*.094,a,.103)
# Two polar sockets hold the central sphere clear of the innermost ring.
for s in [-1,1]:
    d=axes[0].cross(Z).normalized()*s
    tube('Orbit0_Gilt',[C+d*.514,C+d*.693],.026,12)
    bezel('Orbit0_Gilt',C,d,.018,.087,.519,.033,.006,24)
for name in list(batches):
    if name.startswith('Orbit'):pivots[name]=C

# Pillars with gilt mouldings, suspended chain and coral fans
for side in [-1,1]:
    for j,y in enumerate([-4.22,-2.72,2.96,4.21]):
        x=side*(6.72+rand(-.28,.28));h=rand(.58,1.7)
        if side==1 and j not in (0,3):continue
        if side==1:h=.28
        for z,r,b,k in [(-.61,.44,.91,'Rim'),(.29,.36,.12,'Brass'),(.41,.293,h,'Column'),(.38+h,.35,.12,'Brass'),(.5+h,.39,.12,'Column')]:
            tube(k,[(x,y,z),(x,y,z+b)],r,20)
        for l in range(14):
            o=radial(l*tau/14)*.288+V((x,y,0))
            tube('Column',[o+Z*.414,o+Z*(.38+h)],.028,6)
        ring('Brass',(x,y,h+.64),.294,.022)
        ball('Lamp',(x,y,h+.644),(.103,.103,.065))
    if side==1:continue
    for i in range(27):
        t=i/26
        ring('Brass',(side*(6.62-.64*t),-2.72+1.11*t,.79-.58*t-.98*t*(1-t)),.063,.012,X if i%2 else Z,12,5)
def coral(o,d,l,j):
    end=o+d*l
    tube('Coral',[o,end],lambda t:l*(.108-.04*t),6)
    if j:
        for a in [-1,1]:
            coral(end,(d+V((a*rand(.32,.78),rand(-.42,.42),rand(-.1,.1)))).normalized(),l*rand(.57,.84),j-1)
    else:ball('Tips',end,.023,n=6)
for side in [-1,1]:
    for i in range(23):
        y=rand(-5.3,5.3)
        if abs(y)<(2.2 if side==1 else 1.62):continue
        coral(V((side*rand(6.03,6.37),y,.08)),V((rand(-.3,.3),rand(-.4,.4),1)),rand(.12,.33),4)
box('Sea',0,0,-.45,480,480,.184)
# Material assignments are shared with the Unity loader.
styles={
'Floor':('cliff',.8,0),'Rocks':('cliff',.78,0),'Rim':('cliff',.58,0),'Steps':('cliff',.53,0),'Column':('ivory',.51,0),
'Base':('slate',.63,0),'Slate':('court',.59,0),'Brass':('gold',.32,.69),
'Coral':('bc3222',.65,0),'Tips':('ff8653',.46,0),'Core':('17fada',.19,.1,2.15),'Lamp':('ff9619',.24,.18,5),
'Sea':('067078',.24,.21)}
# Seamless three-dimensional turbulence sampled on the sphere. Bake an
# equirectangular albedo so the game and the offline mesh share the same stone.
def mineral():
    n=512
    lat,lon=np.mgrid[0:n,0:2*n]
    a=lon*pi/n;b=(lat/(n-1)-.5)*pi
    x=np.cos(a)*np.cos(b);y=np.sin(a)*np.cos(b);z=np.sin(b)
    def cloud(x,y,z):
        return (np.sin(1.3*x+.7*y+z)*np.sin(1.35*y-1.2*z)+np.cos(x-1.6*y+1.19*z)*np.sin(.67*z+1.3*x)+np.sin(x+y-z))*.4
    q=cloud(5*x,5*y,5*z)+.31*cloud(14*x,14*y,14*z)+.12*cloud(36*x,36*y,36*z)
    a=cloud(6*x+q,5*y+q,4*z+q*1.86)
    b=cloud(12*y+a,11*x-q,9*z+3*a)
    t=np.clip(.43+.26*a+.32*b+.20*q,0,1)
    fil=np.exp(-abs(np.sin(a*5+b*2+q*3))*13)
    fil+=.45*np.exp(-abs(np.sin(q*8+3*a))*24)
    strand=np.stack((.015+.052*t,.04+.59*t*t,.075+.54*t*t),axis=2)
    # Bright mineral inclusions create a luminous depth gradient.
    strand+=np.expand_dims(.028+.67*t**4+.058*np.sin(2*x+y-z)**2,2)*np.array([.24,1,.79])
    strand+=np.expand_dims(fil*(.21+.47*t),2)*np.array([.54,.91,.73])
    # A submerged pinpoint of light breaks up the wider moving highlights.
    point=np.clip(.21*x-.45*y+.866*z,0,1)
    strand+=np.expand_dims(.40*point**12+.78*point**94,2)*np.array([.38,1.,.78])
    im=bpy.data.images.new('Pearl atlas',width=n*2,height=n,alpha=False)
    im.pixels.foreach_set(np.dstack((np.minimum(1,strand),np.ones_like(t))).astype('f').ravel())
    im.filepath_raw=str(dest/'pearl.png');im.file_format='PNG';im.save()
mineral()
styles.update({'Gilt':('f6bb63',.245,.79),'Bronze':('744225',.395,.61),'Enamel':('276568',.32,.23),
    'Opal':('0fa99d',.16,.27,.38),'Core':('0d5355',.245,.16),'Crystal':('bafaf8',.075,0),
    'Gleam':('ffedbc',.17,.13,1.35),'Pin':('2fddc3',.16,.18,.31)})
for name in pivots:styles[name]=styles[name.split('_')[1]]

def mat(k):
    tex,rough,met,*glow=styles[k]
    m=bpy.data.materials.new(k);m.use_nodes=True
    nodes=m.node_tree.nodes;link=m.node_tree.links.new;bs=nodes.get('Principled BSDF')
    bs.inputs['Roughness'].default_value=rough;bs.inputs['Metallic'].default_value=met
    if len(tex)==6:
        color=[(a/255)**2.2 for a in bytes.fromhex(tex)]+[1]
        bs.inputs['Base Color'].default_value=color
        if glow:
            bs.inputs['Emission Color'].default_value=color;bs.inputs['Emission Strength'].default_value=glow[0]
        if k=='Sea':
            noise=nodes.new('ShaderNodeTexNoise');noise.inputs['Scale'].default_value=3850
            bump=nodes.new('ShaderNodeBump');bump.inputs['Strength'].default_value=.75;bump.inputs['Distance'].default_value=.085
            link(noise.outputs[0],bump.inputs['Height']);link(bump.outputs[0],bs.inputs['Normal'])
    else:
        for suffix in ('','_normal'):
            im=nodes.new('ShaderNodeTexImage');im.image=bpy.data.images.load(str(dest/('stone_'+tex+suffix+'.png')),check_existing=True)
            if suffix:
                im.image.colorspace_settings.name='Non-Color'
                normal=nodes.new('ShaderNodeNormalMap');normal.inputs[0].default_value=.6
                link(im.outputs[0],normal.inputs['Color']);link(normal.outputs[0],bs.inputs['Normal'])
            else:link(im.outputs[0],bs.inputs['Base Color'])
    if k=='Core':
        pearl=nodes.new('ShaderNodeTexImage')
        pearl.image=bpy.data.images.load(str(dest/'pearl.png'),check_existing=True)
        link(pearl.outputs[0],bs.inputs['Base Color'])
        link(pearl.outputs[0],bs.inputs['Emission Color'])
        bs.inputs['Emission Strength'].default_value=2.15
        bs.inputs['Coat Weight'].default_value=.42
    if k=='Crystal':
        bs.inputs['Transmission Weight'].default_value=1.0
        bs.inputs['IOR'].default_value=1.39
        bs.inputs['Roughness'].default_value=.075
        bs.inputs['Coat Weight'].default_value=.39
        bs.inputs['Coat Roughness'].default_value=.079
    if k.endswith('Gilt') or k.endswith('Bronze'):
        bs.inputs['Emission Color'].default_value=(.85,.46,.15,1)
        bs.inputs['Emission Strength'].default_value=.20 if k.endswith('Gilt') else .046
    if k.endswith('Enamel') or k.endswith('Bronze') or k.endswith('Gilt'):
        image=nodes.new('ShaderNodeTexImage')
        image.image=bpy.data.images.load(str(dest/'stone_gold.png'),check_existing=True)
        mix=nodes.new('ShaderNodeMixRGB')
        mix.blend_type='MULTIPLY';mix.inputs[0].default_value=.54
        mix.inputs[1].default_value=bs.inputs['Base Color'].default_value
        link(image.outputs[0],mix.inputs[2]);link(mix.outputs[0],bs.inputs['Base Color'])
        brushed=nodes.new('ShaderNodeTexImage')
        brushed.image=bpy.data.images.load(str(dest/'stone_gold_normal.png'),check_existing=True)
        brushed.image.colorspace_settings.name='Non-Color'
        nm=nodes.new('ShaderNodeNormalMap');nm.inputs[0].default_value=.32
        link(brushed.outputs[0],nm.inputs['Color']);link(nm.outputs[0],bs.inputs['Normal'])
        if k.endswith('Enamel'):bs.inputs['Coat Weight'].default_value=.45
    if k=='Slate':
        packed=nodes.new('ShaderNodeTexImage')
        packed.image=bpy.data.images.load(str(dest/'stone_court_finish.png'),check_existing=True)
        packed.image.colorspace_settings.name='Non-Color'
        packed.image.alpha_mode='CHANNEL_PACKED'
        separate=nodes.new('ShaderNodeSeparateColor')
        link(packed.outputs[0],separate.inputs[0])
        link(separate.outputs[0],bs.inputs['Metallic'])
        link(separate.outputs[1],bs.inputs['Roughness'])
        link(separate.outputs[0],bs.inputs['Emission Strength'])
        bs.inputs['Emission Color'].default_value=(.11,.057,.021,1)
    return m
import bmesh
from mathutils import Vector
for k,(vs,fs,sm) in batches.items():
    pivot=pivots.get(k,O)
    me=bpy.data.meshes.new(k);me.from_pydata([v-pivot for v in vs],[],fs);me.update()
    bm=bmesh.new();bm.from_mesh(me);bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:]);bm.to_mesh(me);bm.free()
    obj=bpy.data.objects.new(k,me);scene.collection.objects.link(obj);obj.location=pivot
    me.materials.append(mat(k))
    tile=.81 if k.startswith('Orbit') or k in ['Bronze','Enamel','Gilt'] else 3.2
    uv=me.uv_layers.new()
    for f in me.polygons:
        f.use_smooth=sm[f.index]
        normal=f.normal
        axis=max(range(3),key=lambda i:abs(normal[i]))
        for l in f.loop_indices:
            v=me.vertices[me.loops[l].vertex_index].co
            if k=='Core':
                normal=(v-C).normalized()
                angle=atan2(normal.y,normal.x)%tau
                if (f.center-C).y<0 and angle<.1:angle+=tau
                uv.data[l].uv=(angle/tau,.5+asin(max(-1,min(1,normal.z)))/pi)
                continue
            uv.data[l].uv=(v.x/12+.5,v.y/12+.5) if k=='Slate' else (v[(axis+1)%3]/tile,v[(axis+2)%3]/tile)
    print(k,len(vs),len(fs))
bpy.ops.export_scene.fbx(filepath=str(dest/'board.fbx'),object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',bake_space_transform=True,add_leaf_bones=False,bake_anim=False,path_mode='STRIP')

scene.render.engine='CYCLES';scene.cycles.samples=S;scene.cycles.use_denoising=True
scene.cycles.max_bounces=7
scene.render.resolution_x=W;scene.render.resolution_y=round(W*9/16);scene.render.resolution_percentage=100
scene.world=bpy.data.worlds.new('Sky');scene.world.use_nodes=True
bg=scene.world.node_tree.nodes.get('Background')
scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast'
def lamp(name,p,col,w,r):
    data=bpy.data.lights.new(name,'POINT');data.energy=w;data.color=col;data.shadow_soft_size=r
    obj=bpy.data.objects.new(name,data);scene.collection.objects.link(obj);obj.location=p
    return data
sun=lamp('Sun',(-5,6,9),(1,.83,.62),4,.1);sun.type='SUN';sun=bpy.data.lights['Sun'];sun.angle=.16
bpy.data.objects['Sun'].rotation_euler=V((1,-.63,-.83)).to_track_quat('-Z','Y').to_euler()
lamp('Pearl',C+Z*.82+Y*.09,(.12,.79,1),52,.42)
lamp('Tide',(7.78,.0,.68),(.04,.85,1),54,.54)
for s in (-1,1):lamp('Surf',(s*7,-3,1.04),(.09,.78,1),116,.52)
cam=bpy.data.cameras.new('Battle');co=bpy.data.objects.new('Battle',cam);scene.collection.objects.link(co);scene.camera=co
def render(name,loc,tgt,lens,night=False):
    co.location=loc;co.rotation_euler=(V(tgt)-V(loc)).to_track_quat('-Z','Y').to_euler();cam.lens=lens
    bg.inputs[0].default_value=(.13,.31,.55,1) if night else (.29,.54,.82,1)
    bg.inputs[1].default_value=.32 if night else .45
    sun.energy=2.05 if night else 4.95
    sun.color=(.34,.55,1) if night else (1,.84,.64)
    slate=bpy.data.materials['Slate'].node_tree.nodes.get('Principled BSDF')
    slate.inputs['Emission Color'].default_value=(.39,.17,.045,1) if night else (.11,.057,.021,1)
    scene.render.filepath=str(out/(name+'.png'))
    bpy.ops.render.render(write_still=True)
a=radians(12)
co.location=(0,-20*sin(a),20*cos(a))
co.rotation_euler=(O-co.location).to_track_quat('-Z','Y').to_euler()
cam.lens=45
bg.inputs[0].default_value=(.29,.54,.82,1)
bg.inputs[1].default_value=.45
bpy.context.preferences.filepaths.save_version=0
bpy.ops.file.pack_all()
bpy.ops.wm.save_as_mainfile(filepath=str(out/'Orrery.blend'),compress=True)
render('Instrument',C+V((2.08,-4.65,4.62)),C-Z*.31,39)
render('Day',(0,-20*sin(a),20*cos(a)),O,45)
if W>=1600:
    render('Night',(0,-20*sin(a),20*cos(a)),O,45,True)
    render('Detail',C+V((.51,-.38,4.15)),C+Z*.15,29)
    render('Relief',(-9.6,-7.9,5.6),(-2.7,0,.72),29)

