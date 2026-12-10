"""Bake the MountainPass court in hall-local metres. One shared atlas and opaque material."""
from pathlib import Path
from math import sin, cos, pi, sqrt
import struct
import numpy as np
from PIL import Image, ImageOps, ImageFilter

out=Path("Assets/BladeTrail/Boss/Gatekeeper/Resources/IgrisCourt")
out.mkdir(parents=True,exist_ok=True)
ref=Image.open(sorted(Path("UserSettings/IgrisRefs").glob("*.png"))[0]).convert("RGB")
if ref.width/ref.height<1.65:
    ref=Image.open(sorted(Path("UserSettings/IgrisRefs").glob("*.png"))[-1]).convert("RGB")
rng=np.random.default_rng(4531)
S=256
atlas=Image.new("RGB",(4*S,2*S))
STONE,GOLD,VELVET,TILE,SKY,CREST,METAL,FIRE=range(8)
def tile(i,im):
    im=im.resize((S-4,S-4),Image.Resampling.LANCZOS)
    atlas.paste(Image.fromarray(np.pad(np.asarray(im),((2,2),(2,2),(0,0)),mode='edge')),((i%4)*S,(i//4)*S))
def grain(base,noise):
    fine=rng.normal(0,noise,(S,S))
    cloudy=np.array(Image.fromarray(rng.integers(0,255,(18,18),dtype=np.uint8)).resize((S,S),Image.Resampling.BICUBIC))/255-.5
    return Image.fromarray(np.clip(np.array(base)[None,None,:]+fine[:,:,None]+cloudy[:,:,None]*noise*4,0,255).astype('uint8'))
tile(STONE,grain((76,82,99),5));tile(GOLD,grain((198,152,88),8));tile(VELVET,grain((119,25,48),7))
tile(TILE,grain((92,100,118),8))
# The supplied painting provides the moonlit glazing and the embroidered heraldry.
tile(SKY,ref.crop((788,4,886,220)))
tile(CREST,ref.crop((466,10,558,283)))
tile(METAL,grain((53,58,72),4));tile(FIRE,grain((255,199,102),3))
atlas.save(out/'CourtAtlas.png')
groups={}; group=None; pivot=np.zeros(3)
def part(name,at=(0,0,0)):
    global group,pivot
    pivot=np.array(at);group=([],[],pivot)
    groups[name]=group
def V(*a):return np.array(a,dtype=float)
def face(ps,t,shade=1,uv=None):
    a,b,c=map(np.array,ps[:3]);n=np.cross(b-a,c-a);n=n/max(.00001,np.linalg.norm(n))
    normal_light=.59+.31*abs(n[1])+.13*max(0,-n[0])+.1*max(0,-n[2])
    if t in (SKY,FIRE):normal_light=1.08
    verts,inds,_=group; start=len(verts)
    if uv is None:uv=[(0,0),(1,0),(1,1),(0,1)][:len(ps)]
    for p,(u,v) in zip(ps,uv):
        x,y,z=p
        warm=sum(np.exp(-((abs(x)-9.1)**2+(z-k)**2+(y-2)**2)*.14) for k in (-9,0,8))
        moon=.18*np.exp(-((x-1)**2/34+(z-4)**2/90))
        color=np.clip(np.array([1+.32*warm,.98+.10*warm,1.06+moon])*normal_light*shade*207,0,255).astype(int)
        tex=((t%4+.009+.982*u)/4,1-(t//4+.991-.982*v)/2)
        verts.append(struct.pack('<5f4B',*(np.array(p)-pivot),*tex,*color,255))
    for i in range(1,len(ps)-1):inds.extend((start,start+i,start+i+1))
def box(x,y,z,w,h,d,t,shade=1):
    p=[V(x+i*w/2,y+j*h/2,z+k*d/2) for k in (-1,1) for j in (-1,1) for i in (-1,1)]
    for idx in [(0,2,3,1),(5,7,6,4),(1,3,7,5),(4,6,2,0),(2,6,7,3),(4,0,1,5)]:face([p[i] for i in idx],t,shade)
def lathe(x,z,levels,t,n=10,shade=1,aspect=1):
    rings=[[V(x+r*cos(2*pi*j/n),y,z+r*aspect*sin(2*pi*j/n)) for j in range(n)] for y,r in levels]
    for i in range(len(rings)-1):
        for j in range(n):
            k=(j+1)%n;face([rings[i][j],rings[i+1][j],rings[i+1][k],rings[i][k]],t,shade)
    for j in range(1,n-1):face([rings[-1][0],rings[-1][j],rings[-1][j+1]],t,shade)
def rod(a,b,r,t,shade=1,n=6):
    a=np.array(a);b=np.array(b);d=b-a;d=d/np.linalg.norm(d);u=np.cross(d,(0,0,1) if abs(d[2])<.92 else (0,1,0));u/=np.linalg.norm(u);v=np.cross(d,u)
    for j in range(n):
        q=[r*(u*cos(k*2*pi/n)+v*sin(k*2*pi/n)) for k in [j,j+1]]
        face([a+q[0],b+q[0],b+q[1],a+q[1]],t,shade)
def arch(x,z,base,w,h,t,r=.1):
    for side in [-1,1]:
        prev=V(x+side*w,base,z)
        for i in range(1,11):
            u=i/10;a=V(x+side*w*(1-u**1.7),base+h*u,z)
            rod(prev,a,r,t);prev=a
def window(x,z,base,w,h):
    # Flat glazing behind modeled tracery. Map the entire moon through the central lancet.
    spring=base+h*.73
    for j in range(14):
        u=j/14;v=(j+1)/14
        def height(k):return spring+(1-abs(k*2-1)**.65)*(base+h-spring)
        face([V(x+(u*2-1)*w,base,z),V(x+(v*2-1)*w,base,z),V(x+(v*2-1)*w,height(v),z),V(x+(u*2-1)*w,height(u),z)],SKY,1,[(u,0),(v,0),(v,(height(v)-base)/h),(u,(height(u)-base)/h)])
    arch(x,z-.09,spring,w,h*.27,STONE,.16)
    for s in (-1,1):
        box(x+s*w,(base+spring)/2,z-.05,.32,spring-base,.42,STONE)
        box(x+s*w*.4,(base+spring)/2,z-.14,.082,spring-base,.12,METAL)
        arch(x+s*w*.5,z-.17,spring-.85,w*.48,h*.17,METAL,.062)
    for y in np.arange(base+.8,spring,.99):box(x,y,z-.14,w*2,.05,.09,METAL)
def ring(x,z,y,r,w,t,shade=1,n=96):
    for j in range(n):
        a=2*pi*j/n;b=2*pi*(j+1)/n
        face([V(x+cos(k)*s,y,z+sin(k)*s) for k,s in [(a,r-w),(b,r-w),(b,r),(a,r)]],t,shade)
part('Masonry')
for j,z in enumerate(np.arange(-18.2,16,1.32)):
    for i in range(-8,9):
        x=i*1.75+.875*(j%2)
        box(x,.012,z,1.739,.06,1.309,TILE,rng.uniform(.70,1.02))
for x in (-13.55,13.55):box(x,8,0,.6,16.5,34,STONE,.69)
box(0,9,15.42,27.8,18,.65,STONE,.61)
box(0,16.65,-.5,28,.7,34,STONE,.52)
for z in [-12,-5,2,9,14.4]:
    for s in [-1,1]:
        x=s*11.1
        lathe(x,z,[(0,1.08),(.23,1.09),(.32,.92),(.52,.94),(.68,.69),(9.15,.61),(9.32,.87),(9.58,.94),(9.78,.82)],STONE,12)
        for y in [.28,.65,3.5,9.23,9.63]:lathe(x,z,[(y,.77 if y<9 else .94),(y+.07,.82 if y<9 else .99)],GOLD,12,.84)
        for a in range(8):
            k=a*pi/4;lathe(x+.58*cos(k),z+.58*sin(k),[(.67,.135),(9.14,.122)],STONE,6,.95)
    arch(0,z,9.5,11.1,6.8,STONE,.32);arch(0,z-.17,9.5,11.04,6.68,GOLD,.052)
    for s in [-1,1]:
        for i in range(12):
            u=i/12;v=(i+1)/12
            rod((s*11.1*(1-u**1.6),9.6+6.5*u,z),(s*11.1*(1-v**1.6),9.6+6.5*v,z),.115,METAL)
for x,w,h in [(-4.5,1.18,10.6),(0,1.95,12.4),(4.5,1.18,10.6)]:
    window(x,14.91,3.1,w,h)
for x in [-9,-7.1,7.1,9]:
    lathe(x,14.45,[(.15,.6),(.42,.68),(.62,.43),(10.8,.37),(11,.54),(11.3,.47)],STONE,10)
for i in range(8):
    z=8.9+i*.58; h=(i+1)*.235
    box(0,h/2,z+2.95,14.3-i*.26,h,5.9,STONE,.92)
    box(0,h+.008,z+.025,14.24-i*.26,.032,.065,GOLD,.92)
    box(0,h+.037,z+.30,2.84,.055,.60,VELVET,1.1)
    box(0,h-.1,z-.011,2.84,.22,.03,VELVET,.91)
    for s in [-1,1]:box(s*1.36,h+.070,z+.30,.045,.008,.60,GOLD)
for z in np.arange(-17.5,8.91,.7):
    box(0,.066,z,2.86,.045,.706,VELVET,1.04)
    for s in [-1,1]:box(s*1.36,.093,z,.042,.012,.701,GOLD,.98)
for r,w in [(8.05,.065),(8.24,.028)]:
    ring(0,-1,.101,r,w,GOLD)
# High-backed ebony throne, a gem-cut crest, velvet, layered gold mouldings and finials.
x=0;z=12.65;y=1.90
box(0,y+.29,z,3.64,.58,2.65,METAL);box(0,y+.62,z-.04,3.48,.15,2.46,GOLD)
box(0,y+.91,z-.1,2.96,.54,2.23,VELVET,1.14)
box(0,y+2.65,z+.76,3.44,4.0,.54,METAL);box(0,y+2.77,z+.43,2.80,3.41,.18,VELVET,.99)
face([V(-1.73,y+4.6,z+.48),V(1.73,y+4.6,z+.48),V(0,y+6.52,z+.48)],METAL,1.1)
face([V(-1.33,y+4.35,z+.32),V(1.33,y+4.35,z+.32),V(0,y+5.91,z+.32)],VELVET)
for s in (-1,1):
    for xx,zz,h in [(s*1.60,z+.57,5.12),(s*1.60,z-.94,1.48),(s*.95,z+.60,4.84)]:
        lathe(xx,zz,[(y,.23),(y+h-.28,.14),(y+h,.23),(y+h+.22,.12),(y+h+.64,.004)],GOLD,8)
    box(s*1.58,y+1.21,z,.48,.65,2.36,METAL)
    box(s*1.58,y+1.56,z,.53,.12,2.4,GOLD)
    for inset in [0,.19]:
        rod((s*(1.68-inset),y+4.58,z+.22),(0,y+6.44-inset,z+.22),.079-inset*.15,GOLD)
        rod((s*(1.68-inset),y+.79,z+.21),(s*(1.68-inset),y+4.58,z+.21),.065,GOLD)
lathe(0,z+.4,[(y+6.20,.04),(y+6.54,.17),(y+6.73,.09),(y+7.1,0)],GOLD)
# Free-hanging standards with texture, folds, weighted tips and a modeled spar.
for i,(x,z) in enumerate([(-7.7,13.7),(7.7,13.7),(-11.4,4),(11.4,4),(-11.4,-7),(11.4,-7)]):
    part('Banner'+str(i),(x,11.5,z));rod((x-1.25,11.55,z),(x+1.25,11.55,z),.08,GOLD)
    for j in range(16):
        def cloth(k,u):
            return V(x+(k-.5)*2.2,11.5-u*(5.95+.48*(1-abs(k*2-1))+.17*cos(k*19)),
                     z+.086*sin(k*21)-.23*u*u)
        a=j/16;b=(j+1)/16
        face([cloth(a,1),cloth(b,1),cloth(b,0),cloth(a,0)],CREST,1.36,[(a,0),(b,0),(b,1),(a,1)])
for i,(x,z) in enumerate([(s*9.1,k) for k in (8,0,-9) for s in (-1,1)]):
    part('Brazier'+str(i),(x,0,z))
    lathe(x,z,[(0,.54),(.17,.58),(.25,.39),(.34,.25),(1.22,.16),(1.36,.27),(1.41,.38),(1.69,.57),(1.76,.6),(1.80,.54)],METAL,12,1.2)
    for y,r in [(.18,.5),(1.38,.35),(1.73,.60)]:lathe(x,z,[(y,r),(y+.048,r)],GOLD,12)
    part('Flame'+str(i),(x,1.78,z))
    for k in range(7):
        a=k*2.4; r=.25*(k%3)/2
        lathe(x+r*cos(a),z+r*sin(a),[(1.72,.17),(1.96,.19),(2.2,.103),(2.31+.24*sin(k+1),.008)],FIRE,6,1.15)
for i,x in enumerate((-9.4,9.4)):
    z=10.6; part('EffigyBase'+str(i),(x,0,z))
    for y,w,h in [(.25,2.3,.5),(.62,2.04,.24),(.87,1.78,.29)]:box(x,y,z,w,h,w,STONE)
    for s in (-1,1):
        lathe(x+s*.41,z,[(1.01,.34),(1.38,.29),(1.68,.23),(2.15,.33),(2.6,.35)],STONE,8,.87,1.25)
    lathe(x,z,[(2.1,.85),(2.65,.72),(3.02,.57),(3.56,.78),(3.90,.89),(4.03,.54)],METAL,10,1.43,.67)
    for s in (-1,1):
        lathe(x+s*.77,z,[(3.50,.23),(3.80,.43),(4.07,.21)],STONE,8)
        rod((x+s*.85,3.65,z),(x+s*.59,3.0,z-.28),.225,STONE)
        rod((x+s*.59,3.0,z-.28),(x+s*.18,3.18,z-.7),.19,STONE)
    rod((x,3.55,z-.72),(x,2.81,z-.72),.10,GOLD)
    rod((x-.45,2.94,z-.72),(x+.45,2.94,z-.72),.086,GOLD)
    lathe(x,z-.72,[(1.05,.015),(1.36,.15),(2.90,.17)],STONE,4,1.2,.36)
    part('EffigyCrown'+str(i),(x,4,z))
    lathe(x,z,[(3.96,.2),(4.08,.32),(4.38,.37),(4.61,.28),(4.78,.06)],STONE,10,1,.93)
    face([V(x-.30,4.37,z-.24),V(x,4.29,z-.37),V(x+.30,4.37,z-.24),V(x,4.33,z-.39)],METAL)
    lathe(x,z+.03,[(4.58,.21),(4.86,.23),(5.09,.11),(5.25,.01)],METAL,7,1.1,.52)
    part('Pinnacle'+str(i),(x,3,6.8))
    lathe(x,6.8,[(0,.58),(.38,.55),(.64,.40),(2.85,.32),(3.05,.52),(3.33,.40),(4.15,.025)],STONE,8)
with (out/'Nave.icourt').open('wb') as f:
    f.write(struct.pack('<i',len(groups)))
    for name,(verts,indices,p) in groups.items():
        name=name.encode();f.write(bytes([len(name)])+name+struct.pack('<3f2i',*p,len(verts),len(indices)))
        f.write(b''.join(verts));f.write(np.asarray(indices,dtype='<i4').tobytes())
print(len(groups),'pieces;',sum(len(v[1])//3 for v in groups.values()),'triangles')
