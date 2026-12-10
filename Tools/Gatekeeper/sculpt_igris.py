"""Bake the Gatekeeper's bind-space sculpture and surface atlas from the project root.

Run with Python, NumPy and Pillow, then use Tools/Blade Trail/Bake Igris Boss in Unity.
Coordinates are metres in the existing skeleton's bind pose, with +Z facing the player.
"""
from pathlib import Path
import math
import struct
import numpy as np
from PIL import Image

V = lambda x: np.asarray(x, dtype=float)
UP, FRONT, RIGHT = V((0,1,0)), V((0,0,1)), V((1,0,0))
pi = math.pi
sin, cos = math.sin, math.cos
rng = np.random.default_rng(1907)
base = Path("Assets/BladeTrail/Boss/Gatekeeper")
cache = Path("Library/IgrisWork")
base.mkdir(parents=True, exist_ok=True)
cache.mkdir(parents=True, exist_ok=True)
IRON, EDGE, MAIL, CLOTH, PLUME, GOLD, STEEL, LIGHT = range(8)
bones = ["Root","Pelvis","Spine","Chest","Neck","Head","Cape","UpperArm.L","Forearm.L","Hand.L",
         "UpperArm.R","Forearm.R","Hand.R","Thigh.L","Shin.L","Foot.L","Thigh.R","Shin.R","Foot.R",
         "CrestSpring","CrestFall","CrestEnds","MantleFold","MantleHem",
         "CrestLeft","CrestRight","MantleLeft","MantleRight"]
rest = [(0,.035,0),(0,1.095,0),(0,1.295,0),(0,1.555,0),(0,1.9,.003),(0,2.025,.013),
        (0,1.835,-.120),(-.286,1.825,0),(-.483,1.515,-.004),(-.600,1.225,.067),
        (.286,1.825,0),(.483,1.515,-.004),(.600,1.225,.067),(-.159,1.135,0),(-.190,.655,.022),
        (-.204,.175,-.015),(.159,1.135,0),(.190,.655,.022),(.204,.175,-.015),
        (0,2.252,-.019),(-.045,2.235,-.24),(-.13,1.78,-.34),(0,1.49,-.16),(0,.88,-.23),
        (-.22,1.76,-.50),(.04,1.76,-.49),(-.30,.91,-.28),(.30,.91,-.28)]
bind = dict(zip(bones, map(V,rest)))
positions, records, indices = [], [], []

def unit(p):
    return p/max(.000001,np.linalg.norm(p))

def weights(chain,t):
    for (s,a),(e,b) in zip(chain,chain[1:]):
        if t<=e:
            u=np.clip((t-s)/(e-s),0,1)
            return a,b,float(u*u*(3-2*u))
    return chain[-1][1]

def vert(p, bone, tile, uv=(.5,.5), shade=1):
    a,b,t=(bone,bone,0) if isinstance(bone,str) else bone
    # Each tile has a gutter for bilinear filtering and its own surface response.
    u=(tile%4+.025+.95*np.clip(uv[0],0,1))/4
    v=(1-tile//4+.025+.95*np.clip(uv[1],0,1))/2
    metal=[.83,.89,.15,.03,.27,.84,.96,0][tile]
    gloss=[.70,.84,.28,.22,.57,.77,.80,.2][tile]
    positions.append(V(p))
    records.append((u,v,metal,gloss,int(np.clip(shade,0,1.5)*168),tile==LIGHT,bones.index(a),bones.index(b),t))
    return len(positions)-1

def tri(a,b,c,normal):
    if np.dot(np.cross(positions[b]-positions[a],positions[c]-positions[a]),normal)<0: b,c=c,b
    indices.extend((a,b,c))

def quad(ids,normal):
    a,b,c,d=ids
    tri(a,b,c,normal);tri(a,c,d,normal)

def tube(path,radii,bone,tile,n=8,shade=1):
    pts=list(map(V,path)); old=None
    for i,(p,r) in enumerate(zip(pts,radii)):
        axis=unit(pts[min(i+1,len(pts)-1)]-pts[max(0,i-1)])
        tangent=unit(np.cross(axis,FRONT if abs(axis[2])<.9 else UP))
        side=np.cross(axis,tangent);row=[]
        for j in range(n):
            a=2*pi*j/n
            q=p+r*(tangent*cos(a)+side*sin(a))
            row.append(vert(q,bone,tile,(j/n,i/(len(pts)-1)),shade*(.96+.04*cos(a))))
        if old:
            for j in range(n):
                k=(j+1)%n;quad((old[j],old[k],row[k],row[j]),positions[row[j]]-p)
        old=row

def shell(rows,bone,tile=IRON,n=24,flute=.018):
    # Closed elliptical sections: x, y, z, width, depth; optional vertex weights by height.
    rings=[]
    for i,(x,y,z,rx,rz) in enumerate(rows):
        ring=[]
        for j in range(n):
            a=j*2*pi/n;f=1+flute*cos(6*a)
            p=V((x+rx*sin(a)*f,y,z+rz*cos(a)*f))
            ring.append(vert(p,bone(y) if callable(bone) else bone,tile,(j/n,i/(len(rows)-1)),.93+.08*cos(2*a)))
        if rings:
            for j in range(n):
                k=(j+1)%n;quad((rings[-1][j],rings[-1][k],ring[k],ring[j]),V((sin(a:=j*2*pi/n),0,cos(a))))
        rings.append(ring)
    for ring,dy in [(rings[0],-1),(rings[-1],1)]:
        for j in range(1,n-1):tri(ring[0],ring[j],ring[j+1],UP*dy)

def panel(outline,crest,bone,tile=IRON,out=FRONT,lip=.009,edge=EDGE):
    # A turned-under lip, polished bevel and hammered convex faces around a raised ridge.
    pts=list(map(V,outline));peak=V(crest);normal=unit(V(out))
    tang=unit(np.cross(UP,normal)) if abs(normal[1])<.9 else RIGHT
    bit=unit(np.cross(normal,tang))
    xs=np.array([np.dot(p,tang) for p in pts]);ys=np.array([np.dot(p,bit) for p in pts])
    def uv(p):
        return ((np.dot(p,tang)-min(xs))/max(.001,np.ptp(xs)),(np.dot(p,bit)-min(ys))/max(.001,np.ptp(ys)))
    # A continuous crown across the entire plate. Shared normals follow the rolled
    # steel; the coloured rim and turned edge retain their own hard boundary.
    inset=[p*.952+peak*.048+normal*lip*.40 for p in pts]
    if tile in (IRON, EDGE):
        rim=[vert(p,bone,tile,uv(p),.86) for p in inset]
        for t in (.38,.73):
            ring=[]
            for p in inset:
                q=p*(1-t)+peak*t+normal*(sin(pi*t)*min(.016,np.linalg.norm(peak-p)*.12))
                ring.append(vert(q,bone,tile,uv(q),.94+.12*t))
            for j in range(len(ring)):
                k=(j+1)%len(ring)
                quad((rim[j],rim[k],ring[k],ring[j]),normal)
            rim=ring
        apex=vert(peak,bone,tile,uv(peak),1.08)
        for j in range(len(rim)):tri(rim[j],rim[(j+1)%len(rim)],apex,normal)
    for j,p in enumerate(pts):
        k=(j+1)%len(pts);q=pts[k];a=inset[j];b=inset[k]
        side=unit((p+q)*.5-peak)
        quad([vert(s,bone,MAIL,uv(s),.68) for s in (p-normal*lip,q-normal*lip,q,p)],side)
        quad([vert(s,bone,edge,uv(s),.83+.13*(1+side[1])) for s in (p,q,b,a)],normal+.5*side)
        hi=.92+.13*np.dot(side,unit(V((-.6,.7,.2))))
        if tile not in (IRON,EDGE):
            tri(vert(a,bone,tile,uv(a),hi),vert(b,bone,tile,uv(b),hi),vert(peak,bone,tile,uv(peak),1.13),normal)

def mirror(points,s):
    return [(s*x,y,z) for x,y,z in points]

def paired(points,crest,bone,tile=IRON,out=(0,0,1),lip=.009):
    for s,suffix in [(-1,".L"),(1,".R")]:
        panel(mirror(points,s),mirror([crest],s)[0],bone+suffix if isinstance(bone,str) and bone+suffix in bind else bone,tile,
              mirror([out],s)[0],lip)

def connect(a,b,r0,r1,bone,tile=MAIL):
    tube([a,(a+b)*.5,b],[r0,r0*.55+r1*.45,r1],bone,tile,16)

def cuirass():
    skin=lambda y:weights([(1.06,"Pelvis"),(1.38,"Spine"),(1.61,"Chest")],y)
    shell([(0,1.01,0,.14,.103),(0,1.12,0,.195,.125),(0,1.28,0,.157,.112),
           (0,1.43,0,.161,.124),(0,1.64,0,.236,.153),(0,1.77,-.015,.255,.137),
           (0,1.855,0,.16,.096)],skin,MAIL)
    shell([(0,1.84,0,.103,.085),(0,1.96,.008,.078,.079),(0,2.015,.012,.072,.070)],"Neck",MAIL,20)
    for j in range(5):
        y=1.865+.028*j;r=.116-.0049*j
        shell([(0,y-.023,.009,r*.94,r*.86),(0,y-.006,.009,r,r*.90),
               (0,y,.009,r*1.01,r*.93),(0,y+.008,.009,r*.96,r*.84)],"Neck",IRON,24,.006)
    for i in range(4):
        y=1.24+.084*i;w=.157+.017*i;d=.13+.007*i;b=skin(y)
        paired([(0,y+.046,d),(.58*w,y+.11,.91*d),(w,y+.125,.036),(w*.97,y+.044,.042),
                (.65*w,y-.005,d*.91),(0,y-.091,d+.022)],(.33*w,y+.036,d+.029),b,lip=.006)
        paired([(0,y+.046,-d),(.71*w,y+.10,-d*.8),(w,y+.085,-.025),
                (.88*w,y+.006,-.058),(0,y-.052,-d-.012)],(.41*w,y+.035,-d-.018),b,out=(0,0,-1),lip=.006)
    paired([(0,1.842,.113),(.100,1.879,.091),(.221,1.833,.039),(.274,1.763,.012),
            (.223,1.663,.088),(.135,1.604,.148),(0,1.495,.172)],(.108,1.731,.197),"Chest")
    paired([(0,1.852,-.094),(.135,1.865,-.092),(.253,1.80,-.050),(.213,1.665,-.098),
            (0,1.54,-.165)],(.11,1.735,-.174),"Chest",out=(0,0,-1))
    for s in (-1,1):
        tube(mirror([(.018,1.826,.13),(.095,1.851,.123),(.177,1.839,.087),(.219,1.824,.052)],s),
             [.004,.006,.005,.001],"Chest",EDGE,6)
        # The gorget terminates in two upswept points behind the jaw.
        panel(mirror([(.054,1.837,.107),(.099,1.899,.085),(.159,1.954,-.044),
              (.164,1.863,-.092),(.203,1.828,-.061),(.158,1.825,.062)],s),
              (s*.135,1.866,.040),"Chest",IRON,(s*.82,.24,.47),.005)
        # The keel and inset edge catch narrow reflections even when the steel is nearly black.
        tube(mirror([(.012,1.797,.177),(.061,1.759,.188),(.108,1.731,.200),
              (.137,1.690,.182),(.149,1.635,.144)],s),[.001,.0035,.004,.003,.001],"Chest",EDGE,6)
    panel([(-.08,1.844,.124),(0,1.862,.13),(.08,1.844,.124),(0,1.757,.177)],
          (0,1.814,.171),"Chest",EDGE,lip=.003)
    shell([(0,1.116,0,.172,.125),(0,1.179,0,.181,.13),(0,1.218,0,.165,.119)],"Pelvis",IRON)
    paired([(0,1.198,.126),(.146,1.235,.077),(.181,1.198,.032),(.133,1.159,.112),
            (0,1.10,.155)],(.075,1.184,.148),"Pelvis",lip=.006)
    panel([(-.071,1.131,.137),(0,1.165,.156),(.071,1.131,.137),(.049,1.028,.14),(0,.959,.13),(-.049,1.028,.14)],
          (0,1.073,.17),"Pelvis",lip=.006)

def head():
    # Inset black mask remains visible in the fork below the brows.
    shell([(0,1.957,.046,.024,.048),(0,2.010,.023,.072,.079),(0,2.103,.020,.102,.104),
           (0,2.171,.006,.103,.097),(0,2.217,-.004,.080,.073),(0,2.250,-.014,.045,.043)],"Head",MAIL,28)
    # Fluted frontal keel continues across the crown into the crest socket.
    paired([(0,2.092,.158),(.042,2.145,.135),(.071,2.199,.086),(.057,2.245,.027),
            (.032,2.266,-.018),(0,2.273,-.039),(0,2.220,.097)],(.025,2.197,.139),"Head",lip=.0028)
    paired([(.029,2.134,.142),(.054,2.192,.128),(.077,2.237,.107),(.089,2.275,.098),
            (.100,2.324,.083),(.126,2.410,.050),(.093,2.353,.071),(.066,2.289,.087),
            (.053,2.235,.110)],(.072,2.252,.123),"Head",out=(.30,.05,1),lip=.003)
    paired([(0,2.248,-.019),(.047,2.235,.005),(.087,2.2,.032),(.104,2.164,.043),
            (.081,2.141,.094),(.042,2.125,.131),(0,2.086,.145),(0,2.171,.154)],
           (.038,2.177,.132),"Head",lip=.0038)
    paired([(.021,2.074,.143),(.052,2.097,.140),(.092,2.123,.105),(.115,2.159,.059),
            (.105,2.080,.041),(.078,2.027,.070),(.043,1.986,.104),(.009,1.944,.132)],
           (.059,2.051,.146),"Head",lip=.007)
    # The split has a recessed dark floor. Independent cheeks leave the centre open.
    panel([(-.017,2.084,.126),(0,2.093,.130),(.017,2.084,.126),
           (.007,1.975,.116),(0,1.946,.116),(-.007,1.975,.116)],(0,2.045,.124),"Head",MAIL,lip=.001,edge=MAIL)
    paired([(.028,2.091,.143),(.053,2.111,.138),(.081,2.129,.111),(.065,2.111,.127),
            (.044,2.096,.141)],(.051,2.106,.144),"Head",LIGHT,lip=.0006)
    paired([(.087,2.141,.073),(.116,2.196,.018),(.138,2.215,-.025),
            (.112,2.136,-.055),(.104,2.073,-.021)],(.112,2.149,.019),"Head",out=(.88,.1,.39),lip=.003)
    paired([(.056,2.181,.079),(.076,2.226,.055),(.100,2.281,.007),(.138,2.356,-.041),
            (.122,2.254,-.019),(.109,2.173,-.043),(.090,2.15,.014)],
           (.095,2.201,-.005),"Head",out=(.8,.05,.55),lip=.004)
    paired([(.086,2.112,-.005),(.121,2.159,-.067),(.145,2.173,-.110),
            (.109,2.101,-.079),(.084,2.068,-.05)],(.109,2.125,-.048),"Head",out=(.82,0,-.3),lip=.003)
    paired([(0,2.24,-.022),(.075,2.206,-.065),(.096,2.148,-.051),(.081,2.056,-.063),
            (.045,2.004,-.069),(0,1.998,-.084)],(.057,2.135,-.099),"Head",out=(0,0,-1),lip=.004)
    shell([(0,2.222,-.025,.044,.047),(0,2.241,-.026,.057,.053),(0,2.259,-.034,.050,.046),
           (0,2.270,-.039,.046,.043)],"Head",IRON,24)

def limbs():
    for s,k in [(-1,".L"),(1,".R")]:
        arm,fore,hand=("UpperArm"+k,"Forearm"+k,"Hand"+k)
        hip,shin,foot=("Thigh"+k,"Shin"+k,"Foot"+k)
        for a,b,r0,r1,bn in [(arm,fore,.085,.066,arm),(fore,hand,.074,.047,fore),
                              (hip,shin,.119,.082,hip),(shin,foot,.081,.052,shin)]:
            connect(bind[a],bind[b],r0,r1,bn)
        # Three flared steel bells fit concentrically. The tallest point is towards
        # the neck; the outer shelf flows over the arm into one pointed tip.
        for tier in range(3):
            x=.324+.027*tier;y=1.865-.064*tier
            previous=None
            for h,r,finish in [(.075,.12,IRON),(.069,.46,IRON),(.046,.70,IRON),
                                 (.008,.82,IRON),(-.040,1,IRON),(-.044,1.005,EDGE),(-.051,.94,MAIL)]:
                ring=[]
                for j in range(28):
                    a=2*pi*j/28;outer=max(0,cos(a))
                    p=(s*(x+(.119+.037*outer**5)*r*cos(a)),y+h-.046*r*outer**2,
                       -.006+(.166-.011*tier)*r*sin(a))
                    ring.append(vert(p,arm,finish,(j/28,r),.94+.06*cos(2*a)))
                if previous:
                    for j in range(28):
                        a=2*pi*(j+.5)/28;k=(j+1)%28
                        quad((previous[j],previous[k],ring[k],ring[j]),(s*cos(a),.56,sin(a)))
                else:
                    crown=vert((s*x,y+.077,-.006),arm,IRON,(.50,.02))
                    for j in range(28):tri(ring[j],ring[(j+1)%28],crown,UP)
                previous=ring
            if tier==0:
                panel(mirror([(.235,y+.035,.074),(.299,y+.066,.054),(.357,y+.045,.103),
                      (.415,y-.009,.079),(.480,y-.082,.029),(.398,y-.047,.128),
                      (.330,y-.027,.151),(.253,y-.044,.111)],s),
                      (s*.342,y+.006,.155),arm,IRON,(s*.24,.30,1),.004)
        for joint,r,bn in [(bind[fore],.074,fore),(bind[shin],.082,shin)]:
            for j in (-1,0,1):
                c=joint+UP*(j*.018)
                shell([(c[0],c[1]-.009,c[2],r*.96,r),(c[0],c[1],c[2],r*1.08,r*1.05),
                       (c[0],c[1]+.008,c[2],r,r*.95)],bn,MAIL,14,.012)
            out=V((s,0,0));c=joint+out*(r*.87)
            tube([c,c+out*.015,c+out*.020],[.026,.025,.016],bn,EDGE,12)
        for bone,rows in [(fore,[(.489,1.493,.079,.077),(.508,1.435,.085,.088),(.544,1.35,.066,.076),(.58,1.27,.047,.052)]),
                          (shin,[(.19,.615,.080,.085),(.193,.49,.075,.09),(.199,.32,.060,.065),(.204,.20,.051,.054)])]:
            shell([(s*x,y,.013 if bone==shin else .036,rx,rz) for x,y,rx,rz in reversed(rows)],bone,IRON,20,.016)
        for idx,(t,r) in enumerate([(.37,.084),(.61,.081),(.82,.073)]):
            c=bind[arm]*(1-t)+bind[fore]*t
            shell([(c[0],c[1]-.061,c[2],r*.85,r*.81),(c[0],c[1]-.012,c[2],r,r*.97),
                   (c[0],c[1]+.049,c[2],r*.87,r*.86)],arm,IRON,16)
        panel(mirror([(.429,1.529,.035),(.469,1.589,.047),(.531,1.536,.032),(.566,1.488,-.022),
            (.519,1.469,.061),(.477,1.463,.075)],s),(s*.492,1.516,.089),fore,IRON,(s*.25,.1,1))
        for j in range(2):
            y=1.453-j*.099;x=.504+j*.041
            panel(mirror([(x-.058,y+.066,.04),(x+.016,y+.096,.061),(x+.068,y+.052,.013),
                (x+.066,y-.061,.029),(x+.04,y-.108,.076),(x-.033,y-.065,.097)],s),
                (s*(x+.013),y+.006,.114),fore,IRON,(s*.2,0,1),.006)
        h=bind[hand]
        shell([(h[0],h[1]-.103,h[2]+.025,.049,.041),(h[0],h[1]-.049,h[2]+.023,.056,.047),
               (h[0],h[1]+.015,h[2],.049,.047),(h[0],h[1]+.036,h[2]-.004,.045,.044)],hand,IRON,16)
        for j in range(4):
            off=(j-1.5)*.021;start=h+V((off,-.065,.051))
            mid=start+V((s*.004,-.038,.009));end=mid+V((-s*.009,-.038+(j%3)*.004,-.027))
            tube([start,mid,end,end+V((0,-.005,-.018))],[.013,.012,.010,.004],hand,IRON,8,1.03)
        tube([h+V((-s*.041,-.018,.018)),h+V((-s*.061,-.053,.039)),h+V((-s*.044,-.084,.063))],
             [.019,.018,.010],hand,IRON,8)
        # Side tassets and fluted thigh plates move with the leg.
        for j in range(3):
            y=1.15-j*.089;x=.182+.016*j
            panel(mirror([(x-.108,y+.048,.104),(x-.011,y+.108,.128),(x+.085,y+.087,.07),
                (x+.14,y-.056,.022),(x+.105,y-.027,.102),(x-.052,y-.109,.145)],s),
                (s*x,y+.008,.169),hip,out=(s*.32,.1,1),lip=.007)
        panel(mirror([(.105,.945,.094),(.182,1.01,.118),(.247,.939,.052),(.264,.795,.032),
            (.209,.692,.102),(.161,.731,.13),(.111,.822,.115)],s),(s*.18,.865,.159),hip,out=(s*.1,0,1))
        panel(mirror([(.117,.666,.086),(.179,.757,.125),(.223,.712,.096),(.271,.753,.02),
            (.255,.64,.028),(.198,.566,.122),(.139,.608,.113)],s),(s*.189,.661,.177),shin,out=(s*.08,.05,1))
        for j in range(2):
            y=.53-.17*j;x=.193+.004*j
            panel(mirror([(x-.073,y+.055,.091),(x-.014,y+.118,.133),(x+.072,y+.055,.079),
                (x+.057,y-.074,.046),(x+.012,y-.167,.090),(x-.053,y-.090,.083)],s),
                (s*x,y+.001,.141-.01*j),shin,lip=.006)
        x=s*.204
        shell([(x,.040,.091,.072,.166),(x,.063,.099,.081,.178),(x,.093,.082,.076,.164),
               (x,.14,.018,.063,.105),(x,.21,-.005,.057,.075)],foot,MAIL,20)
        for j in range(3):
            z=.015+.064*j;y=.15-.025*j;w=.075-.009*j
            panel([(x-w,y,.005+z),(x,y+.055,z-.026),(x+w,y,z+.004),(x+w*.78,y-.039,z+.077),
                   (x,y-.037,z+.12),(x-w*.78,y-.039,z+.077)],(x,y+.015,z+.07),foot,IRON,(0,.8,.55),.004)
        panel([(x-.068,.078,.18),(x,.112,.17),(x+.068,.078,.18),(x+.041,.053,.257),
               (x,.045,.318),(x-.041,.053,.257)],(x,.089,.243),foot,IRON,(0,.8,.5),.004)

def sword():
    hand="Hand.R";grip=bind[hand]+V((0,-.067,.037));axis=unit(V((.065,-1,.14)))
    across=unit(RIGHT-axis*np.dot(RIGHT,axis));front=unit(np.cross(axis,across))
    def p(x,d,z):return grip+across*x+axis*d+front*z
    tube([p(0,d,0) for d in [-.145,-.123,-.095,.048,.083,.106]],
         [.016,.033,.027,.026,.035,.029],hand,MAIL,14)
    for i in range(10):
        d=-.108+i*.019
        tube([p(.026*cos(a),d+.013*a/(2*pi),.026*sin(a)) for a in np.linspace(0,2*pi,15)],
             [.0038]*15,hand,GOLD if i in (0,9) else MAIL,5,.78)
    tube([p(0,d,0) for d in [-.192,-.165,-.136,-.118]],[.002,.036,.034,.021],hand,GOLD,8)
    for side in (-1,1):
        outline=[(.003,.061),(.045,.077),(.074,.105),(.141,.119),(.177,.089),(.159,.15),
                 (.191,.183),(.109,.157),(.078,.141),(.037,.142),(.019,.178)]
        for face in (-1,1):
            panel([p(side*x,d,face*.014) for x,d in outline],p(side*.052,.116,face*.044),
                  hand,GOLD,front*face,.004,GOLD)
            # A raised, chamfered quillon follows the existing wing of the crossguard.
            tube([p(side*x,d,face*z) for x,d,z in
                  [(.022,.112,.038),(.055,.116,.047),(.096,.129,.030),
                   (.141,.137,.023),(.173,.160,.016)]],
                 [.006,.008,.006,.004,.001],hand,GOLD,6,1.22)
    # Six-sided blade cross-section: polished cutting edge, fuller and central spine.
    shape=[(-1,0),(-.67,.65),(-.22,.82),(0,.56),(.22,.82),(.67,.65),(1,0)]
    heights=[(.124,.063,.026),(.18,.081,.028),(.212,.068,.025),(.84,.058,.018),
             (1.025,.042,.014),(1.122,.002,.002)]
    for face in (-1,1):
        prev=None
        for i,(d,w,z) in enumerate(heights):
            row=[vert(p(x*w,d,h*z*face),hand,STEEL,((x+1)/2,i/5),1.28 if abs(x)>.95 else .69 if x==0 else .98) for x,h in shape]
            if prev:
                for j in range(len(row)-1):quad((prev[j],row[j],row[j+1],prev[j+1]),front*face)
            prev=row
        panel([p(-.045,.118,face*.022),p(0,.090,face*.031),p(.045,.118,face*.022),
               p(.021,.169,face*.028),p(0,.227,face*.025),p(-.021,.169,face*.028)],
              p(0,.139,face*.054),hand,GOLD,front*face,.003,GOLD)

def mantle():
    # The hem profile is sampled in fabric space. Broad pennants break up the skyline,
    # while smaller notches are concentrated in the bottom fifth of the cloth.
    hem=[(0,.12),(.028,.27),(.051,.20),(.080,.38),(.102,.55),(.133,.28),
         (.157,.35),(.183,.19),(.221,.14),(.257,.31),(.279,.28),(.308,.47),
         (.335,.17),(.362,.10),(.397,.18),(.423,.15),(.455,.26),(.490,.39),
         (.508,.57),(.534,.29),(.558,.34),(.590,.20),(.625,.24),(.660,.16),
         (.700,.30),(.736,.25),(.772,.43),(.799,.63),(.831,.40),(.862,.51),
         (.890,.34),(.922,.24),(.953,.26),(.977,.16),(1,.075)]
    columns=np.unique(np.r_[np.linspace(0,1,50),[u for u,_ in hem]])
    for face in (-1,1):
        rows=[]
        for i in range(17):
            t=i/16; row=[]
            for j,u in enumerate(columns):
                a=(u-.5)*pi*.91
                bottom=np.interp(u,[p[0] for p in hem],[p[1] for p in hem])
                y=1.848-1.71*t+(bottom-.135)*t**3
                folds=8.2*a+.85*sin(3.7*a+1.6*t)+1.12*t*sin(4*a)-.9*t*t
                pleat=(cos(folds)+.26*cos(2*folds+.45))*(.015+.056*t)
                width=.265+.32*t+.065*t*t*cos(4*a)
                x=sin(a)*width+.055*t*t+.040*t*sin(folds)
                z=-.157-(.085+.29*t)*cos(a)-.23*t*t-.044*t*sin(3*a)+pleat+face*.0025
                tip="MantleLeft" if u<.30 else "MantleRight" if u>.69 else "MantleHem"
                chain=[(0,"Cape"),(.27,"MantleFold"),(.86,tip)]
                row.append(vert((x,y,z),weights(chain,t),CLOTH,(u,t),
                                (.86+.12*cos(folds)+.055*cos(2*folds))*(.72 if face==1 else 1)))
            if rows:
                for j in range(len(columns)-1):
                    quad((rows[-1][j],row[j],row[j+1],rows[-1][j+1]),FRONT*face)
            rows.append(row)

def flowing_lock(knots,t):
    i=min(len(knots)-2,int(t*(len(knots)-1)))
    u=t*(len(knots)-1)-i
    a,b,c,d=(knots[max(0,i-1)],knots[i],knots[i+1],knots[min(len(knots)-1,i+2)])
    return .5*((2*b)+(-a+c)*u+(2*a-5*b+4*c-d)*u*u+(-a+3*b-3*c+d)*u**3)

def plume():
    # A few broad overlapping vanes carry the mass. Narrower flyaways follow
    # independent S curves, reaching different lengths and turning edge-on at the tips.
    for k in range(27):
        a=k*2.39996;side=cos(a);depth=sin(a);wisp=k>=20
        spread=.5+.5*sin(2.73*k);reach=1.02+.47*spread+(.16 if wisp else 0)
        knots=list(map(V,[(.024*side,2.256,-.034+.022*depth),
            (-.028+.065*side,2.42+.048*spread,-.119+.035*depth),
            (-.095+.126*side,2.445+.115*spread,-.284+.068*depth),
            (-.180+.166*side,2.258+.085*depth,-.430+.069*depth),
            (-.292+.224*side,1.93+.075*depth,-.565+.102*depth),
            (-.286+.238*side+.074*sin(2*a),1.61+.088*side,-.699+.126*depth),
            (-.140+.206*side+.146*sin(1.6*a),reach,-.631+.126*depth+.047*side)]))
        if wisp:knots[-2]+=V((.095*side,.03,-.12))
        broad=(.062+.038*spread) if not wisp else (.011+.013*spread)
        end="CrestLeft" if side<-.4 else "CrestRight" if side>.4 else "CrestEnds"
        chain=[(0,"Head"),(.31,"CrestSpring"),(.56,"CrestFall"),(.90,end)]
        rows=[]
        for i in range(27):
            t=i/26;centre=flowing_lock(knots,t)
            tangent=unit(flowing_lock(knots,min(1,t+.003))-flowing_lock(knots,max(0,t-.003)))
            ang=a+.8*sin(t*pi)+.85*t
            normal=unit(V((cos(ang),.26*(1-t),sin(ang))))
            across=unit(np.cross(tangent,normal));normal=unit(np.cross(across,tangent))
            width=broad*(.28+.72*sin(pi*min(.99,t*.81+.08))**.65)*(1-t**2.45)+.0006
            row=[]
            for x,h in [(-1,0),(-.55,.63),(-.03,1),(.50,.64),(1,0),(0,-.28)]:
                p=centre+across*x*width+normal*h*width*.25
                row.append(vert(p,weights(chain,t),PLUME,((x+1)*.5,t),
                                .81+.13*sin(a)+.17*h+.12*spread))
            if rows:
                for j in range(6):
                    m=(j+1)%6
                    quad((rows[-1][j],row[j],row[m],rows[-1][m]),normal*(1 if j<4 else -1))
            rows.append(row)

def atlas():
    size=256
    y,x=np.mgrid[0:size,0:size];u=x/(size-1);v=y/(size-1)
    image=Image.new("RGBA",(4*size,2*size))
    palette=[(72,21,31),(139,49,57),(29,21,27),(53,16,28),
             (149,18,34),(177,135,81),(152,154,161),(240,242,254)]
    for tile,rgb in enumerate(palette):
        noise=rng.random((size,size))-.5
        broad=.5*np.sin(u*12+v*6)+.28*np.sin(u*27-v*13)+.22*np.cos(v*24)
        pat=1+.045*broad+.026*noise
        if tile in [IRON,EDGE,GOLD,STEEL]:
            pat+=.046*np.sin((u+v*.22)*310)+.024*np.sin((u*.12+v)*490)
            for _ in range(53):
                xc,yc=rng.random(2);slope=rng.uniform(-.5,.6);length=rng.uniform(.025,.19)
                scratch=np.maximum(0,1-np.abs((u-xc)-slope*(v-yc))/.0025)*np.maximum(0,1-np.abs(v-yc)/length)
                pat+=rng.uniform(-.23,.23)*scratch
            if tile==STEEL:
                facet=np.abs(2*u-1)
                pat*=.77+.31*facet+.19*np.exp(-((facet-.68)/.12)**2)
        elif tile==PLUME:
            vein=np.cos((np.abs(u-.50)*.80+v)*225)
            pat=.87+.12*np.cos((u-.49)*5)+.12*np.exp(-np.abs(u-.49)*29)+.052*vein+.04*broad
        elif tile==CLOTH:
            pat=.83+.08*broad+.055*np.sin(u*232+v*307)*np.cos(v*261)
            pat-=.18*np.maximum(0,v-.73)/.27
        elif tile==MAIL:pat=.85+.07*np.cos((u+v)*130)*np.cos((u-v)*130)+.065*broad
        rgba=np.empty((size,size,4),dtype=np.uint8)
        rgba[:,:,:3]=np.clip(np.array(rgb)[None,None,:]*pat[:,:,None],0,255)
        rgba[:,:,3]=np.clip(198+23*broad+25*noise,0,255)
        image.paste(Image.fromarray(rgba),(tile%4*size,tile//4*size))
    image.save(base/"CourtSurfaces.png")

cuirass();head();limbs();sword();mantle();plume();atlas()
with (cache/"sculpt.bin").open("wb") as f:
    def write(fmt,*values):f.write(struct.pack("<"+fmt,*values))
    write("ii",len(positions),len(indices))
    for p,r in zip(positions,records):write("7f4Bf",*p,*r)
    write(str(len(indices))+"i",*indices)
print(f"{len(positions):,} vertices, {len(indices)//3:,} triangles")
