"""Generate the tiling density and filament field used by the rogue spirit shaders."""
from pathlib import Path
import struct
import zlib
import numpy as np

size = 128
y, x = np.mgrid[:size, :size] / size
rng = np.random.default_rng(9307)

def noise(x, y, frequency):
    lattice = rng.random((frequency, frequency))
    u, v = x * frequency, y * frequency
    i, j = np.floor(u).astype(int), np.floor(v).astype(int)
    u, v = u-i, v-j
    u, v = u*u*(3-2*u), v*v*(3-2*v)
    a = lattice[j % frequency, i % frequency] * (1-u) + lattice[j % frequency, (i+1) % frequency] * u
    b = lattice[(j+1) % frequency, i % frequency] * (1-u) + lattice[(j+1) % frequency, (i+1) % frequency] * u
    return a * (1-v) + b * v

def normalize(field):
    low, high = np.percentile(field, [1, 99])
    return np.clip((field-low)/(high-low), 0, 1)

bend = noise(x, y, 3)
twist = noise(x, y, 3)
u, v = x+.23*bend, y+.24*twist
density = normalize(.52*noise(u,v,4)+.30*noise(u,v,8)+.13*noise(u,v,16)+.05*noise(u,v,32))
ridges = np.exp(-7*np.abs(np.sin(2*np.pi*(3*u+2*v+1.12*bend+.34*noise(u,v,7)))))
curl = normalize(.77*noise(u,v,6)+.23*noise(u,v,19))
rgb = (255*np.stack([density,ridges,curl],axis=2)).astype('uint8')

def chunk(tag, data):
    return struct.pack('>I',len(data))+tag+data+struct.pack('>I',zlib.crc32(tag+data)&0xffffffff)

raw = b''.join(b'\0'+row.tobytes() for row in rgb)
path = Path('Assets/BladeTrail/Jobs/Rogue/Resources/ShadowAssassin/SpiritFlow.png')
path.write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',size,size,8,2,0,0,0))
                 +chunk(b'IDAT',zlib.compress(raw,9))+chunk(b'IEND',b''))
