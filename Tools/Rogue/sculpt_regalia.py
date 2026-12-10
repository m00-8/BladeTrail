"""Bake the bind-space geometry for AbyssModelBake.Build, from the project root (Python + NumPy)."""
from pathlib import Path
from math import sin,cos,pi,sqrt
import struct,numpy as np
v=lambda p:np.array(p,dtype=float)
bones=[];ids={}
def bone(n,p,at):
 ids[n]=len(bones);bones.append((n,ids.get(p,-1),v(at)))
bone('Pelvis',None,(0,.90,0));bone('Spine','Pelvis',(0,1.055,0));bone('Chest','Spine',(0,1.29,0));bone('Head','Chest',(0,1.55,0))
for side,s in [('L',-1),('R',1)]:
 def b(n,p,xyz):bone(n+side,p if p in ('Pelvis','Chest') else p+side,(s*xyz[0],*xyz[1:]))
 b('Arm','Chest',(.218,1.461,0));b('Elbow','Arm',(.278,1.177,.015));b('Wrist','Elbow',(.295,.925,.035))
 b('Hip','Pelvis',(.098,.915,0));b('Knee','Hip',(.108,.502,.026));b('Ankle','Knee',(.115,.085,-.012))
bone('Cape','Chest',(0,1.442,-.081));bone('Train','Cape',(0,1.055,-.144));bone('Hem','Train',(0,.755,-.182))
# Base pigment, metallic specular, emissive strength. All pieces share a single skinned draw.
palette=[((4,2,9),0,0),((30,24,44),.08,0),((53,39,70),.14,0),((67,60,83),.62,0),((110,94,129),.72,0),((105,67,147),.42,.10),((119,43,212),.68,.73),((211,163,255),.23,1.0),((47,34,47),.15,0),((99,82,96),.56,0)]
verts=[];tris=[];ghost=[]
def vert(p,mat,b,uv=(0,0),shade=1):
 if b=='Head':p=(p[0],1.557+.957*(p[1]-1.557),p[2])
 if isinstance(b,str):b=(b,b,0.)
 rgb,metal,glow=palette[mat];verts.append((p,[min(255,round(x*shade)) for x in rgb],metal,glow,uv,ids[b[0]],ids[b[1]],b[2]));return len(verts)-1
def tri(i,j,k,g=False):
 tris.extend((i,j,k))
 if g:ghost.extend((i,j,k))
def wrap(rows,closed=True,g=False):
 for low,high in zip(rows,rows[1:]):
  for j in range(len(low) if closed else len(low)-1):
   k=(j+1)%len(low);tri(low[j],low[k],high[j]);tri(low[k],high[k],high[j])
 if g:
  # The translucent imprint only needs the outer silhouette and centre folds.
  along=sorted(set(range(0,len(rows),3))|{len(rows)-1})
  across=sorted(set(range(0,len(rows[0]),2))|{len(rows[0])-1})
  for a,b in zip(along,along[1:]):
   for j,k in zip(across,across[1:]+([across[0]] if closed else [])):
    ghost.extend((rows[a][j],rows[a][k],rows[b][j],rows[a][k],rows[b][k],rows[b][j]))
def loft(b,rows,mat,n=16,g=False):
 rings=[]
 for i,(x,y,z,rx,rz) in enumerate(rows):
  ring=[]
  for j in range(n):
   a=2*pi*j/n;ring.append(vert((x+rx*sin(a),y,z+rz*cos(a)),mat,b,(j/n,i/max(1,len(rows)-1)),.92+.08*cos(a)))
  rings.append(ring)
 wrap(rings,g=g)
 for j in range(1,n-1):tri(rings[0][0],rings[0][j],rings[0][j+1],g);tri(rings[-1][0],rings[-1][j+1],rings[-1][j],g)
def tube(points,r,mat,b,n=5):
 rows=[]
 for i,p in enumerate(points):
  d=v(points[min(i+1,len(points)-1)])-v(points[max(0,i-1)]);d/=max(1e-9,np.linalg.norm(d))
  axis=np.cross(d,(0,0,1) if abs(d[2])<.9 else (0,1,0));axis/=np.linalg.norm(axis);q=np.cross(d,axis)
  rows.append([vert(v(p)+r*(cos(2*pi*j/n)*axis+sin(2*pi*j/n)*q),mat,b,(i,j/n)) for j in range(n)])
 wrap(rows)
def panel(b,outline,center,mat,trim=None,g=False):
 c=v(center)
 def surface(p,shade):
  return vert(p,mat,b,(p[0]*3,p[1]*3+p[2]),shade)
 for i in range(len(outline)):
  a=v(outline[i]);d=v(outline[(i+1)%len(outline)])
  shade=.88+.14*(.5+.5*cos(2*pi*i/len(outline)))
  if trim is not None and mat in (2,3):
   # A shallow chamfer catches the light before the main facets meet at the ridge.
   ai=.91*a+.09*c+v((0,0,.002));di=.91*d+.09*c+v((0,0,.002))
   tri(surface(a,shade*.86),surface(d,shade*.86),surface(ai,shade*1.13),g)
   tri(surface(d,shade*.86),surface(di,shade*1.13),surface(ai,shade*1.13),g)
   a,d=ai,di
  tri(surface(a,shade),surface(d,shade),surface(c,shade+.03),g)
 if trim is not None:tube(outline+[outline[0]],.0028,trim,b)
def mirrored(shape,s):return [(s*x,y,z) for x,y,z in shape]
def jewel(b,x,y,z,w,h,depth):
 shape=[(x,y+h,z),(x+w*.78,y+h*.31,z),(x+w,y-.13*h,z),(x,y-h,z),(x-w,y-.13*h,z),(x-w*.78,y+.31*h,z)]
 panel(b,shape,(x,y,z+depth),6,4)
 inner=[(x+(a-x)*.48,y+(b0-y)*.57,c+depth*.65) for a,b0,c in shape]
 panel(b,inner,(x-.002,y+.005,z+depth*1.09),6)
# Tailored gambeson, high gorget and plated waist.
loft('Pelvis',[(0,.825,0,.137,.083),(0,.89,0,.154,.102),(0,.97,0,.14,.096),(0,1.068,0,.122,.09)],1)
loft('Spine',[(0,.99,0,.133,.091),(0,1.105,0,.13,.092),(0,1.237,.004,.163,.108),(0,1.317,0,.182,.105)],2)
loft('Chest',[(0,1.23,0,.162,.103),(0,1.354,.002,.201,.124),(0,1.451,-.002,.215,.114),(0,1.506,0,.153,.088),(0,1.53,0,.075,.067)],1,24)
loft('Chest',[(0,1.448,0,.162,.098),(0,1.495,-.001,.118,.079),(0,1.555,-.003,.073,.065),(0,1.598,-.008,.069,.059)],2,22)
for s in [-1,1]:
 def plate(b,shape,c,mat,trim=None):panel(b,mirrored(shape,s),(c[0]*s,*c[1:]),mat,trim)
 plate('Chest',[(.018,1.435,.126),(.155,1.473,.091),(.192,1.443,.056),(.16,1.371,.085),(.064,1.303,.113),(.029,1.337,.125)],(.103,1.395,.135),3,4)
 # Angular overlapping chest lames trace the sternum rather than horizontal bands.
 for i in range(3):
  y=1.285-i*.054;w=.157-i*.008
  plate('Spine',[(.008,y+.031,.121),(w,y+.072,.069),(w-.012,y+.023,.078),(.048,y-.035,.116),(.009,y-.018,.12)],(.076,y+.011,.127),2+i%2,3)
 for dx,dy in [(0,0),(.025,.011)]:
  tube(mirrored([(.055+dx,1.37+dy,.134),(.103+dx,1.395+dy,.138),(.142+dx,1.44+dy,.107)],s),.0021,5,'Chest')
 plate('Chest',[(.01,1.48,.094),(.139,1.5,.079),(.123,1.474,.11),(.024,1.425,.132)],(.076,1.473,.117),3,9)
# The diamond is set high between the two layers of the mantle. Individual colour
# facets meet along an offset ridge, so the cut stays legible in either eye.
def diamond(bone, x, y, z, width, height):
 corners=[v((x,y+height,z)),v((x+width,y,z)),v((x,y-height,z)),v((x-width,y,z))]
 panel(bone,corners,(x,y,z+.009),3,4)
 rim=[v((x+(p[0]-x)*.82,y+(p[1]-y)*.83,z+.008)) for p in corners]
 ridge=v((x-width*.13,y+height*.13,z+.037))
 for i in range(4):
  a,b=rim[i],rim[(i+1)%4]
  tri(vert(a,6,bone,shade=.83),vert(b,6,bone,shade=.98),vert(ridge,7 if i in (0,3) else 6,bone))
 tube([rim[0],ridge,rim[2]],.0018,7,bone)
diamond('Chest',0,1.431,.15,.044,.073)
# Crossed sash following the curvature of the waist, with raised piping.
for direction in [-1,1]:
 rows=[]
 for j in range(41):
  a=2*pi*j/40;row=[]
  for offset in [-.018,.018]:
   row.append(vert((.149*sin(a),1.05+direction*.078*sin(a)+offset,.111*cos(a)),8,'Pelvis'))
  rows.append(row)
 wrap(rows,False)
# Hip straps, pointed tabard, clasp and double belt loops.
for y,rx,rz in [(1.034,.143,.099),(.987,.147,.105)]:
 loft('Pelvis',[(0,y-.018,0,rx,rz),(0,y+.018,0,rx,rz)],8,22)
 for edge in [-1,1]:loft('Pelvis',[(0,y+edge*.015,0,rx+.002,rz+.002),(0,y+edge*.015+.0025,0,rx+.002,rz+.002)],9,22)
panel('Pelvis',[(-.037,1.045,.106),(0,1.059,.111),(.037,1.045,.106),(.027,1.011,.109),(0,.994,.112),(-.027,1.011,.109)],(0,1.032,.119),3,9)
jewel('Pelvis',0,1.032,.12,.012,.018,.006)
for s in [-1,1]:
 plate('Pelvis',[(.02,.98,.107),(.129,.978,.065),(.147,.904,.078),(.113,.675,.109),(.064,.595,.115),(.042,.795,.113)],(.095,.861,.124),2,3)
 tube(mirrored([(.052,.953,.113),(.105,.893,.12),(.086,.748,.122),(.068,.675,.119)],s),.002,5,'Pelvis')
# Close-fitting mask and a sculpted open hood. Nested loops leave a deep recess around both eyes.
loft('Head',[(0,1.557,.009,.04,.048),(0,1.592,.008,.075,.077),(0,1.655,-.002,.09,.087),(0,1.733,-.008,.083,.076),(0,1.763,-.01,.05,.05)],0,24)
def opening(a):
 x,y=sin(a),cos(a)
 return (.107*x*(1-.29*max(y,0)+.17*max(-y,0)),1.672+.108*y+.011*max(y,0)**9,
         .102+.019*max(y,0)**4-.055*max(-y,0)-.024*abs(x))
rings=[]
# Folded cowl sweeps toward the wearer's right and ends in a turned-back point.
for layer,(rx,ry,dx,dy,dz) in enumerate([(1,1,0,0,0),(1.07,1.025,0,.001,-.008),
     (1.11,1.06,.004,.009,-.058),(1.02,1.03,.014,.017,-.124),
     (.78,.83,.035,.032,-.174),(.48,.54,.063,.064,-.199),
     (.24,.30,.097,.101,-.211),(.08,.09,.132,.117,-.215),(.009,.014,.164,.122,-.219)]):
 ring=[]
 for j in range(48):
  a=j*2*pi/48;x,y,z=opening(a);t=layer/8
  fold=1+.053*sin(5*a+2*t)*sin(pi*t)
  ring.append(vert((dx+x*rx*fold,1.672+(y-1.672)*ry*fold+dy,z*(1-t)+dz),
      2 if layer==1 else 1,'Head',(j/48,t),.90+.17*cos(5*a+1.6*t)))
 rings.append(ring)
wrap(rings,g=True)
for flank in [-1,1]:
 # Fold the hood back on itself along the jaw. The pointed lining frames the
 # dark face from the front and gives the opening physical thickness in profile.
 rows=[]
 for i in range(17):
  a=flank*(.17+2.67*i/16);p=v(opening(a));rise=sin(pi*i/16)
  rows.append([vert(p+v((flank*w*rise,-.012*t*rise,-.018*t)),m,'Head',(t,i/16))
       for t,w,m in [(0,0,5),(.3,.009,2),(.7,.019,2),(1,.027,1)]])
 wrap(rows,False)
tube([opening(i*2*pi/64) for i in range(65)],.0024,5,'Head')
for s in [-1,1]:
 # A violet bevel around each pupil-less eye reads against a completely black face.
 outline=[(.012,1.683,.095),(.033,1.687,.096),(.071,1.706,.083),(.058,1.686,.089),(.035,1.678,.095)]
 plate('Head',outline,(.042,1.687,.100),6)
 plate('Head',[(.020,1.684,.098),(.043,1.689,.098),(.065,1.701,.089),(.048,1.685,.096),(.032,1.681,.098)],(.04,1.687,.101),7)
# A wrapped collar forms a continuous V from the lower hood to the brooch.
# Raised welts cross the front; the rear stands higher to cradle the cowl.
for band in range(3):
 rings=[]
 for row in range(6):
  t=row/5;ring=[]
  for j in range(56):
   a=2*pi*j/56;front=max(0,cos(a));side=abs(sin(a))
   bulge=sin(pi*t);rx=.086+.084*t+.010*band+.008*bulge
   rz=.079+.052*t+.009*band+.008*bulge
   y=1.595-.041*t-.033*band-.053*t*front**4+.033*t*side+.012*sin(a+.9*band)
   ring.append(vert((rx*sin(a),y,rz*cos(a)-.009),2 if row in (0,4) else 1,'Chest',(j/56,t),
       .86+.12*bulge+.12*side))
  rings.append(ring)
 wrap(rings)
# Articulated limbs. Sleeve and boot profiles include soft joint overlaps; armor rides a single bone.
for suffix,s in [('L',-1),('R',1)]:
 arm='Arm'+suffix;el='Elbow'+suffix;wr='Wrist'+suffix;hip='Hip'+suffix;knee='Knee'+suffix;ank='Ankle'+suffix
 def limb(b,rows,mat,n=16):loft(b,[(s*x,y,z,rx,rz) for x,y,z,rx,rz in rows],mat,n)
 limb(arm,[(.276,1.154,.014,.045,.049),(.264,1.221,0,.052,.056),(.253,1.307,-.001,.065,.066),(.234,1.409,0,.075,.078),(.215,1.48,0,.052,.066)],1)
 limb(el,[(.294,.916,.035,.032,.038),(.285,1.002,.027,.042,.048),(.276,1.106,.015,.056,.057),(.277,1.192,.016,.047,.046)],2)
 for i in range(3):
  y=1.25+i*.032
  limb(arm,[(.253,y,0,.066,.064),(.251,y+.011,0,.066,.064)],2)
 # Soft sleeves disappear beneath the overlapping shoulder mantle.
 plate(el,[(.245,1.143,.057),(.286,1.17,.07),(.333,1.12,.041),(.324,.996,.041),(.296,.947,.067),(.26,1.015,.063)],(.294,1.074,.087),3,4)
 for j in range(2):
  tube(mirrored([(.273+j*.014,1.109,.078),(.297,1.072,.088),(.296,1.001,.073)],s),.0026,5,el)
 limb(wr,[(.302,.826,.046,.035,.034),(.298,.861,.046,.046,.039),(.297,.901,.04,.041,.042),(.295,.938,.034,.031,.036)],1,14)
 for i in range(4):
  x=.269+i*.017;limb(wr,[(x,.802+.008*abs(i-1),.068,.008,.009),(x,.81+.006*abs(i-1),.081,.01,.012),(x,.849,.077,.011,.012),(x,.867,.061,.012,.014)],2,8)
 limb(wr,[(.26,.844,.08,.012,.014),(.253,.862,.073,.014,.017),(.26,.884,.054,.018,.016)],2,10)
 limb(hip,[(.108,.487,.026,.054,.055),(.106,.555,.021,.064,.068),(.104,.709,.005,.083,.089),(.096,.837,-.001,.09,.095),(.092,.939,0,.065,.079)],1,20)
 for y in [.698,.773]:limb(hip,[(.105,y,.009,.085,.089),(.104,y+.022,.009,.086,.09)],8)
 limb(knee,[(.115,.081,-.012,.042,.046),(.114,.174,-.009,.047,.05),(.111,.293,-.018,.071,.074),(.109,.396,-.003,.069,.071),(.108,.516,.02,.057,.057)],2,18)
 # Rounded leather under each poleyn stays visible through deep knee flexion.
 limb(knee,[(.108,.449,.025,.046,.050),(.108,.473,.025,.060,.062),(.108,.502,.026,.065,.067),(.108,.530,.025,.056,.058),(.108,.550,.022,.035,.040)],1,18)
 for j in range(3):
  y=.66+j*.060
  plate(hip,[(.044,y+.075,.075),(.112,y+.043,.102),(.175,y-.005,.048),(.164,y-.042,.054),(.091,y+.004,.104),(.049,y+.026,.092)],
       (.106,y+.029,.107),2,3)
 for j in range(2):
  y=.22+j*.076
  plate(knee,[(.056,y+.051,.038),(.102,y+.066,.081),(.155,y+.040,.055),(.149,y+.024,.055),(.106,y+.043,.087),(.060,y+.032,.052)],(.11,y+.051,.089),2,3)
 plate(knee,[(.052,.492,.059),(.103,.554,.071),(.162,.503,.053),(.153,.463,.065),(.11,.429,.099),(.071,.454,.085)],(.105,.491,.111),3,4)
 plate(knee,[(.063,.421,.049),(.109,.447,.082),(.151,.415,.049),(.137,.193,.041),(.11,.128,.047),(.08,.231,.05)],(.108,.337,.091),3,3)
 tube(mirrored([(.105,.418,.088),(.109,.334,.093),(.112,.187,.062)],s),.003,5,knee)
 limb(ank,[(.115,.013,.048,.057,.118),(.115,.032,.053,.061,.131),(.115,.051,.053,.062,.128),(.115,.077,.017,.057,.092),(.115,.103,-.006,.047,.061),(.115,.139,-.012,.048,.052)],1,20)
 limb(ank,[(.115,.012,.054,.059,.129),(.115,.023,.054,.06,.133)],3,20)
 for j in range(3):
  z=.014+j*.040;y=.109-j*.021
  plate(ank,[(.063,y-.016,z),(.115,y+.014,z-.008),(.167,y-.016,z),(.162,y-.022,z+.034),(.115,y-.005,z+.052),(.067,y-.022,z+.034)],
        (.115,y+.009,z+.019),3,3)
 # Split skirt leaves wrap over the thigh. Weight them to both the belt and
 # the moving leg so they neither swing rigidly from the pelvis nor clip the knee.
 for leaf in range(3):
  rows=[]
  for i in range(11):
   t=i/10;a=.34+leaf*.5+.55*t;span=.41*(1-t*t)+.006
   row=[]
   for j in range(5):
    u=j/2-1;angle=a+u*span
    px=s*(.164+.085*t)*sin(angle);pz=(.125+.055*t)*cos(angle)
    py=.971-(.28+.076*leaf)*t+.033*u*(1-t)
    row.append(vert((px,py,pz+.009*(1-abs(u))),5 if j==0 and leaf==1 else 2 if j<3 else 1,
                    ('Pelvis',hip,.77*t),((u+1)/2,t),.88+.2*sin(pi*t)))
   rows.append(row)
  wrap(rows,False)
# Curved shoulder leaves sweep from the gorget toward the sides and back.
# Varying lengths and folded ridges give the silhouette its wind-torn asymmetry.
for side in [-1,1]:
 for tier in range(3):
  for leaf in range(6):
   a=-.82+leaf*.49
   reach=(.160+.050*tier)*(1.39 if side>0 else .85)*(1+.21*sin(leaf*4+tier))
   rows=[]
   for i in range(9):
    t=i/8
    cx=side*(.046+(.12+.015*tier)*sin(a+1.02)+reach*t*(.75+.24*cos(a)))
    cz=.097*cos(a+1.02)-.015-.15*t*sin(a+.22)
    cy=1.50+.024*tier-.071*t+.054*sin(pi*t)-.09*t*(1-tier*.29)+.032*t*t*sin(leaf*4+tier)
    span=(.045+.026*sin(pi*t))*(1-t**1.9)
    row=[]
    for j in range(5):
     u=j/2-1;crease=(1-abs(u))*.020*sin(.4+pi*.83*t)
     p=(cx+side*.023*u*(1-t),cy+u*.026*(1-t)+crease,cz+u*span)
     row.append(vert(p,5 if j==0 and tier==2 else 2 if j<=2 else 1,
            ('Chest','Cape',max(0,min(.7,(a+.15)*.35*t))),((u+1)*.5,t),.75+.22*(1-abs(u))+.25*t*t))
    rows.append(row)
   wrap(rows,False,True)
# Individual twisting flyaway panels, separated by real gaps. Each strip has a
# folded ridge, a bruise-violet underside and a bright selvedge that tapers out.
def bw(t):
 if t<.37:return ('Cape','Train',t/.37)
 if t<.74:return ('Train','Hem',(t-.37)/.37)
 return 'Hem'
for j in range(9):
 u=(j-4)/4; phase=j*1.64
 rows=[]
 for k in range(19):
  t=k/18; wind=.5+.5*sin(phase)
  cx=.205*u*(1+.48*t)+(.12+.25*wind)*t*t+.072*sin(2*pi*t+phase)*t
  cy=1.448-(1.09+.19*wind-.15*abs(u))*t+.046*sin(2*pi*t+phase)*t
  cz=-.09-(.14+.16*wind)*t-.06*cos(u*pi*.5)-.08*sin(2*pi*t+phase)*t
  width=(.055+.025*wind)*(1-.15*t)*max(.005,1-t**3.1)
  twist=.35*sin(phase+6*t)+.43*u
  row=[]
  for q in range(7):
   f=q/3-1
   p=(cx+width*f*cos(twist),cy+.045*f*t*(1-t*t)*sin(phase+t*4),cz+width*f*sin(twist)-.019*(1-abs(f))*(1-t))
   m=5 if q<2 and t>.58 and j%3!=1 else 2 if q in (1,2,5) else 1
   row.append(vert(p,m,bw(t),((f+1)/2,t),.72+.24*(1-abs(f))+.47*t*t))
  rows.append(row)
 wrap(rows,False,True)
# Write the authoring mesh in bind space for the Unity native prefab bake.
out=Path('Library/AbyssReview/model.bin')
out.parent.mkdir(parents=True,exist_ok=True)
with out.open('wb') as f:
 def put(fmt,*args):f.write(struct.pack('<'+fmt,*args))
 put('i',len(bones))
 for n,parent,p in bones:
  name=n.encode();put('B',len(name));f.write(name);put('i3f',parent,*p)
 put('i',len(verts))
 for p,rgb,m,e,uv,a,b,w in verts:put('3f3B4f2Bf',*p,*rgb,m,e,*uv,a,b,w)
 for indices in [tris,ghost]:put('i',len(indices));put(str(len(indices))+'i',*indices)
print(len(verts),'vertices;',len(tris)//3,'triangles;',len(bones),'bones')

# One small, tileable surface map shared by cloth, leather and forged metal.
# Put the diagonal twill, leather grain and fine scratches in separate channels.
import zlib
size=128
y,x=np.mgrid[:size,:size]
rng=np.random.default_rng(231)
def noise():
 a=rng.random((size,size))
 return (a+np.roll(a,1,0)+np.roll(a,1,1))/3-.5
weave=.49+.15*np.cos(2*pi*(x+y)/8)+.09*np.cos(2*pi*(x-y)/4)+.26*noise()
leather=.52+.33*noise()+.12*np.sin(2*pi*x/32+.8*np.sin(2*pi*y/16))
metal=.49+.12*np.cos(2*pi*x/8+.8*np.cos(2*pi*y/64))+.16*noise()
pixels=(np.stack([weave,leather,metal],axis=-1).clip(0,1)*255).astype('uint8')
def chunk(tag,data):
 return struct.pack('>I',len(data))+tag+data+struct.pack('>I',zlib.crc32(tag+data)&0xffffffff)
tex=Path('Assets/BladeTrail/Jobs/Rogue/Resources/ShadowAssassin/RegaliaGrain.png')
raw=b''.join(b'\0'+row.tobytes() for row in pixels)
tex.write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',size,size,8,2,0,0,0))
                +chunk(b'IDAT',zlib.compress(raw,9))+chunk(b'IEND',b''))
