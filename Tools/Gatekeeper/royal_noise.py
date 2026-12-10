"""Pack tileable smoke, incandescent filaments and granular breakup into one small VFX map."""
from pathlib import Path
import numpy as np
from PIL import Image
n=256;rng=np.random.default_rng(6273)
y,x=np.mgrid[:n,:n]/n
def octave(grid):
    knots=rng.random((grid,grid))
    u=x*grid;v=y*grid;i=u.astype(int);j=v.astype(int);u-=i;v-=j
    u=u*u*(3-2*u);v=v*v*(3-2*v)
    a=knots[j%grid,i%grid]*(1-u)+knots[j%grid,(i+1)%grid]*u
    b=knots[(j+1)%grid,i%grid]*(1-u)+knots[(j+1)%grid,(i+1)%grid]*u
    return a*(1-v)+b*v
f=sum(octave(k)*a for k,a in [(3,.43),(7,.27),(14,.16),(29,.085),(57,.055)])
f=(f-f.min())/(f.max()-f.min())
warp=f+.10*np.sin(2*np.pi*(2*x+y))+.05*np.sin(2*np.pi*(x-4*y))
vein=(1-abs(np.sin((3*y+warp*2.6+.2*np.sin(x*2*np.pi))*2*np.pi)))**2.1
grain=np.clip(.6*octave(82)+.4*octave(34),0,1)
Image.fromarray(np.uint8(255*np.dstack((f,vein,grain)))).save(Path('Assets/BladeTrail/Boss/Gatekeeper/Resources/IgrisCourt/EmberFlow.png'))

