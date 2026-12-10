"""Deterministic baked surfaces and heraldic glass for the ruined court."""
from math import sin, cos, pi
import numpy as np
from PIL import Image, ImageDraw

def marble(size, rng):
    y,x=np.mgrid[:size,:size]/size
    vein=np.abs(np.sin(2*pi*(x+y*.67+.05*np.sin(4*pi*y)+.015*np.sin(12*pi*x))))
    gray=8*np.exp(-15*vein)+46*np.exp(-120*vein)+rng.normal(0,2,vein.shape)
    return Image.fromarray(np.uint8(np.clip(gray[:,:,None]+np.array([31,36,49]),0,255)))

def glass(size):
    n=512
    im=Image.new('RGB',(n,n),(16,11,29)); d=ImageDraw.Draw(im)
    def at(r,a):return (256+r*cos(a),256+r*sin(a))
    colors=[(122,27,53),(64,45,83),(166,53,62),(55,73,102),(101,49,79)]
    for band,(r1,r2,count) in enumerate([(68,102,16),(102,159,16),(159,196,32),(196,247,32)]):
        for i in range(count):
            a=i*2*pi/count;b=(i+1)*2*pi/count;c=(a+b)/2
            d.polygon([at(r1,a),at((r1+r2)/2,a-.025),at(r2,c),at(r2,b),at(r1,b)],fill=colors[(i+band*2)%len(colors)],outline=(23,19,31),width=3)
            d.line([at(r1,a),at(r2,c)],fill=(155,101,78),width=2)
    for r in [70,102,158,196,247]:d.ellipse((256-r,256-r,256+r,256+r),outline=(195,132,95),width=3)
    for i in range(16):
        a=i*2*pi/16; d.polygon([at(113,a),at(151,a-.065),at(209,a),at(151,a+.065)],fill=(81,38,67),outline=(198,133,98),width=2)
    d.ellipse((188,188,324,324),fill=(235,92,74))
    rng=np.random.default_rng(917)
    for _ in range(85):
        x,y=rng.integers(195,316,2);r=int(rng.integers(2,10))
        if (x-256)**2+(y-256)**2<(62-r)**2:d.ellipse((x,y,x+r*1.7,y+r),fill=(215,78+r,65+r))
    return im.resize((size,size),Image.Resampling.LANCZOS)

def standard(size):
    im=Image.new('RGB',(256,256),(109,23,48));d=ImageDraw.Draw(im)
    for i in range(0,256,4):d.line((i,0,i,256),fill=(92+i%19,24,43))
    for x in [11,16,239,244]:d.line((x,0,x,256),fill=(177,122,78),width=2)
    gold=(207,166,104)
    d.polygon([(128,25),(139,60),(131,145),(128,175),(124,145),(118,60)],fill=gold)
    d.line([(90,90),(119,102),(137,102),(166,90)],fill=gold,width=7)
    for s in [-1,1]:
        for j in range(5):
            x=128+s*(14+j*8);y=148-j*10
            d.polygon([(x,y),(x+s*9,y-34),(x+s*14,y-16)],fill=gold)
    return im.resize((size,size))

def decorate(part,V,face,box,rod,lathe,arch,stone,gold,metal,glass_tile):
    part('Vault')
    for x in [-10.4,10.4]:
        for z in [-6,9]:
            lathe(x,z,[(0,1.2),(.12,1.24),(.22,1.1),(.52,.99),(.60,1.08),(.72,1.02)],stone,8)
            lathe(x,z,[(.55,1.06),(.59,1.08)],gold,8)
    for z in [-12,-5,2,9,14.4]:
        for s in [-1,1]:
            for off in [-2.8,2.8]:
                prev=(s*11.1,10,z)
                for j in range(1,12):
                    t=j/11; p=(s*11.1*(1-t**1.43),10+12.2*t,z+off*t)
                    rod(prev,p,.19,stone,1.05);prev=p
            # Broken flying buttresses and slender upper galleries.
            box(s*12.5,11.1,z,2.55,.4,1.1,stone)
            lathe(s*12.5,z,[(11.3,.59),(17.2,.26),(17.8,.57),(18.1,.37)],stone,8)
    # The inner vault conceals the exterior roof without changing the fortress facade.
    for s in [-1,1]:
        for j in range(12):
            a=j/12;b=(j+1)/12
            def vault(t,z):return V(s*12.9*(1-t),11.1+9.4*(1-(1-t)**1.7),z)
            face([vault(a,-16),vault(b,-16),vault(b,15),vault(a,15)],stone,.53+(j%3)*.055)
    # Recessed entrance vestibule frames the nave.
    for s in [-1,1]:
        box(s*8.35,3.9,-15.5,10.2,7.8,3.6,stone,.58)
        box(s*3.36,2.5,-15.6,.34,5.1,3.6,metal,.8)
    box(0,7,-15.6,7,2.2,3.6,stone,.64)
    arch(0,-13.64,3.4,3.35,2.64,stone,.26)
    # Leaded rose, projected through the moulded octagonal surround.
    cy=13.25;cz=14.60;r=5.35
    for i in range(80):
        if i%10==0:
            k=i//10
            part('RoseGlass' if k==0 else 'RoseShard'+str(k),(0,cy,cz))
        a=i*pi/40;b=(i+1)*pi/40
        face([V(0,cy,cz),V(r*cos(a),cy+r*sin(a),cz),V(r*cos(b),cy+r*sin(b),cz)],glass_tile,1.48,[(.5,.5),(.5+.49*cos(a),.5+.49*sin(a)),(.5+.49*cos(b),.5+.49*sin(b))])
    part('RoseFrame')
    for rr,th,tile in [(r+.32,.28,stone),(r+.04,.075,gold),(r-.08,.045,metal)]:
        for i in range(48):
            a=i*pi/24;b=(i+1)*pi/24
            rod((rr*cos(a),cy+rr*sin(a),cz-.14),(rr*cos(b),cy+rr*sin(b),cz-.14),th,tile)
    part('ChainedGallery')
    for s in [-1,1]:
        for z in [-9,1,11]:
            for j in range(22):
                t=j/21;x=s*(5.6+6.1*t);y=15-5.7*sin(pi*t)
                # Alternating oval chain links.
                prev=None
                for k in range(9):
                    a=k*pi/4;p=(x+(.21 if j%2 else .09)*cos(a),y+.27*sin(a),z+.16*cos(a)*(j%2==0))
                    if prev:rod(prev,p,.040,metal,1.48,4)
                    prev=p
    # Broken layered ashlar and exposed teeth behind the west gallery.
    part('Breach')
    for row in range(7):
        for col in range(12):
            if row+col%5>7:continue
            z=-6.5+col*.84+.36*(row%2);box(-12.87,row*.47+.24,z,.48,.45,.80,stone,.62+row*.033)
    # A shattered pointed window, angled ledges and splintered buttresses.
    for j in range(9):
        z=1.8+j*.64;rod((-12.76,6+.38*j,z),(-12.23,7.12+.33*j,z+.24),.22,stone,.9,5)
    for s in [-1,1]:
        for j in range(19):
            z=-7+j*.93;h=.24+(j*17%9)*.14
            box(s*(12.65+(j%3)*.21),h/2,z,.52+j%4*.13,h,.75,stone,.75)
    part('Fractures')
    for s in [-1,1]:
        for z in [-5,2,9]:
            x=s*10.46
            for j in range(8):
                rod((x,2+j*.6,z+.25*sin(j*2)),(x,2+(j+1)*.6,z+.25*sin((j+1)*2)),.047,metal,.45,4)
    part('FloorRifts')
    for i in range(11):
        a=i*2*pi/11
        for j in range(8):
            def p(k):
                r=2+k*1.07;off=.28*sin(k*2+i)
                return (cos(a)*r+sin(a)*off,.126,sin(a)*r-cos(a)*off-1)
            rod(p(j),p(j+1),.042,metal,.35,4)

