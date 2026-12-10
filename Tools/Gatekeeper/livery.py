from pathlib import Path
from PIL import Image, ImageOps, ImageChops
base=Path('Assets/BladeTrail/Boss/Gatekeeper')
names=['CS_Enamel','CS_Mantle','CS_Plume','CS_Visor','Sentinel_Enamel','GO_Gilding','CS_Eyes','White']
atlas=Image.new('RGB',(2048,1024),'white')
for i,name in enumerate(names[:-1]):
    tex=Image.open(base/'MeshyModels'/'Textures'/(name+'.png')).convert('RGB')
    if name=='CS_Visor':
        eyes=Image.open(base/'MeshyModels/Textures/CS_Eyes.png').convert('RGB').resize(tex.size)
        tex=ImageChops.lighter(tex,eyes)
    tex=tex.resize((504,504),Image.Resampling.LANCZOS)
    tile=ImageOps.expand(tex,border=4)
    for edge,box in [('L',(0,0,1,504)),('R',(503,0,504,504)),('T',(0,0,504,1)),('B',(0,503,504,504))]:
        strip=tex.crop(box)
        tile.paste(strip.resize((4,504) if edge in 'LR' else (504,4)),{'L':(0,4),'R':(508,4),'T':(4,0),'B':(4,508)}[edge])
    atlas.paste(tile,(i%4*512,i//4*512))
atlas.save(base/'LiveryAtlas.png')

