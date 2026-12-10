"""Render the three looping court movements, spatial one-shots and stone reverb."""
import subprocess
from pathlib import Path
import numpy as np
import imageio_ffmpeg
out=Path('Assets/BladeTrail/Boss/Gatekeeper/Resources/IgrisAudio');out.mkdir(exist_ok=True)
rate=24000;rng=np.random.default_rng(9112)
def save(name,x):
    x=x/(max(.5,np.max(np.abs(x)))*1.10)
    subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(),'-v','error','-y','-f','f32le','-ar',str(rate),'-ac','1','-i','-','-c:a','libvorbis','-q:a','3',str(out/(name+'.ogg'))],input=x.astype('<f4').tobytes(),check=True)
def tone(t,f):return np.sin(2*np.pi*f*t)
def echo(x):
    y=x.copy()
    for d,gain in [(.093,.24),(.18,.18),(.286,.09),(.39,.05)]:
        i=int(d*rate);y[i:]+=x[:-i]*gain
    return y
for phase in range(1,4):
    beat=[.69,.57,.46][phase-1];length=32*beat;t=np.arange(round(rate*length))/rate
    y=np.zeros(len(t))
    for i in range(32):
        shift=[0,0,-2,-5][i//8];bass=73.416*2**(shift/12)
        k=int(i*beat*rate);u=t[:min(len(t)-k,round(beat*rate*4))]
        if i%4==0:
            e=np.minimum(1,u/.14)*np.exp(-u/1.6)
            y[k:k+len(u)]+=e*(tone(u,bass)*.35+tone(u,bass*1.5)*.13+tone(u,bass*2.006)*.15)
        if i%(4-phase)==0:
            env=np.exp(-u/(beat*.48));f=bass*2**([0,7,3,0,6,5,-2,-5][i%8]/12)
            y[k:k+len(u)]+=env*(tone(u,f*2)*.22+tone(u,f*4.009)*.064)
        if i%2==0 or phase==3:
            y[k:k+len(u)]+=.28*np.exp(-u*10)*np.sin(2*np.pi*(42*u+1.9*(1-np.exp(-u*18))))
    save('Phase'+str(phase),echo(y)*np.minimum(1,t/.035)*np.minimum(1,(length-t)/.09))
t=np.arange(12*rate)/rate
n=np.convolve(rng.normal(0,1,len(t)),np.ones(97)/97,'same')
save('Wind',n*(.30+.12*tone(t,1/12))+.025*tone(t,49)*tone(t,1/12)**2+.02*tone(t,714)*np.exp(-((t-6.4)/.49)**2))
for i in range(17):
    t=np.arange(int(rate*(1.45 if i<9 else 2.3)))/rate
    f=[92,175,70,246,182,97,57,155,229,43,69,103,58,78,324,82,37][i]
    n=rng.normal(0,1,len(t));n=np.convolve(n,np.ones(8)/8,'same')
    x=(.5*tone(t,f)+.21*tone(t,2.49*f)+.10*tone(t,4.03*f))*np.exp(-t*(6 if i<4 else 3))
    x+=n*np.exp(-t*(22 if i==13 else 7))*.62
    if i in (4,5,7,10,11):x+=.22*np.sin(2*np.pi*(f*t+73*t*t))*np.exp(-t*3.2)
    if i==16:x+=.65*tone(t,38)*np.exp(-t*2)+n*.32*np.exp(-((t-.32)/.18)**2)
    if i==13:x*=np.exp(-t*9)
    save('Cue'+str(i),echo(x)*np.minimum(1,t/.009))

