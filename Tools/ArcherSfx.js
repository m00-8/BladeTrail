// Procedural archer sound effects for BladeTrail. Usage: node Tools/ArcherSfx.js Assets/Archer/Resources/TrailSounds [Name ...]
// With names given, only those are written.
const fs = require("fs"), path = require("path");
const SR = 44100;
const out = process.argv[2], only = process.argv.slice(3);
if (!out) throw new Error("output folder?");

function rng(seed) { let s = seed >>> 0 || 1; return () => { s ^= s << 13; s >>>= 0; s ^= s >>> 17; s ^= s << 5; s >>>= 0; return s / 4294967296; }; }

// RBJ biquad whose cutoff may change every sample.
class Biquad {
  constructor(type, f, q) { this.type = type; this.x1 = this.x2 = this.y1 = this.y2 = 0; this.set(f, q || .707); }
  set(f, q) {
    f = Math.min(Math.max(f, 10), SR * .45); q = q || this.q || .707; this.q = q;
    const w = 2 * Math.PI * f / SR, c = Math.cos(w), s = Math.sin(w), a = s / (2 * q);
    let b0, b1, b2; const a0 = 1 + a, a1 = -2 * c, a2 = 1 - a;
    if (this.type === "lp") { b0 = (1 - c) / 2; b1 = 1 - c; b2 = (1 - c) / 2; }
    else if (this.type === "hp") { b0 = (1 + c) / 2; b1 = -(1 + c); b2 = (1 + c) / 2; }
    else { b0 = a; b1 = 0; b2 = -a; }
    this.b0 = b0 / a0; this.b1 = b1 / a0; this.b2 = b2 / a0; this.a1 = a1 / a0; this.a2 = a2 / a0;
  }
  run(x) { const y = this.b0 * x + this.b1 * this.x1 + this.b2 * this.x2 - this.a1 * this.y1 - this.a2 * this.y2; this.x2 = this.x1; this.x1 = x; this.y2 = this.y1; this.y1 = y; return y; }
}
const env = (t, a, d) => t < 0 ? 0 : t < a ? t / a : Math.exp(-(t - a) / d);
const sat = (x, k) => Math.tanh(x * k) / Math.tanh(k);
const bell = (t, c, w) => Math.exp(-(((t - c) / w) ** 2));

// A sine whose pitch glides exponentially from f0 to f1 over time g.
function glide(n, f0, f1, g, offset = 0) {
  const b = new Float32Array(n); let ph = 0;
  for (let i = 0; i < n; i++) { const t = i / SR - offset; if (t < 0) continue; const f = f1 + (f0 - f1) * Math.exp(-t / g); ph += 2 * Math.PI * f / SR; b[i] = Math.sin(ph); }
  return b;
}
function brown(r) { let v = 0; return () => { v = (v + .02 * (r() * 2 - 1)) / 1.02; return v * 3.5; }; }
// Sparse impulses: debris, crackle, creak.
function crackle(n, r, density, shape) {
  const b = new Float32Array(n);
  for (let i = 0; i < n; i++) { const t = i / SR; if (r() < density(t) / SR) { const a = (r() * .7 + .3) * (r() < .5 ? -1 : 1); const len = Math.floor(SR * (shape || .0006)); for (let k = 0; k < len && i + k < n; k++) b[i + k] += a * (1 - k / len) * (k % 2 ? -1 : 1); } }
  return b;
}
// A small Freeverb, mono.
function reverb(x, mix, room, damp) {
  const combs = [1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617].map(d => ({ buf: new Float32Array(d), i: 0, f: 0 }));
  const alls = [556, 441, 341, 225].map(d => ({ buf: new Float32Array(d), i: 0 }));
  const y = new Float32Array(x.length);
  for (let n = 0; n < x.length; n++) {
    const inp = x[n] * .015; let s = 0;
    for (const c of combs) { const o = c.buf[c.i]; c.f = o * (1 - damp) + c.f * damp; c.buf[c.i] = inp + c.f * room; c.i = (c.i + 1) % c.buf.length; s += o; }
    for (const a of alls) { const o = a.buf[a.i]; a.buf[a.i] = s + o * .5; s = o - s; a.i = (a.i + 1) % a.buf.length; }
    y[n] = x[n] * (1 - mix) + s * mix * 2;
  }
  return y;
}
function finish(name, x, peak = .89) {
  if (only.length && !only.includes(name)) return;
  const hp = new Biquad("hp", 22, .7); let m = 0;
  for (let i = 0; i < x.length; i++) { x[i] = hp.run(x[i]); }
  const fade = Math.floor(SR * .004), tail = Math.floor(SR * .03);
  for (let i = 0; i < fade; i++) x[i] *= i / fade;
  for (let i = 0; i < tail; i++) x[x.length - 1 - i] *= i / tail;
  for (const v of x) m = Math.max(m, Math.abs(v));
  const g = peak / (m || 1), data = Buffer.alloc(x.length * 2); let rms = 0;
  for (let i = 0; i < x.length; i++) { const v = Math.max(-1, Math.min(1, x[i] * g)); rms += v * v; data.writeInt16LE(Math.round(v * 32767), i * 2); }
  const h = Buffer.alloc(44);
  h.write("RIFF", 0); h.writeUInt32LE(36 + data.length, 4); h.write("WAVE", 8); h.write("fmt ", 12); h.writeUInt32LE(16, 16);
  h.writeUInt16LE(1, 20); h.writeUInt16LE(1, 22); h.writeUInt32LE(SR, 24); h.writeUInt32LE(SR * 2, 28); h.writeUInt16LE(2, 32); h.writeUInt16LE(16, 34);
  h.write("data", 36); h.writeUInt32LE(data.length, 40);
  fs.writeFileSync(path.join(out, name + ".wav"), Buffer.concat([h, data]));
  console.log(name, (x.length / SR).toFixed(2) + "s", "rms", Math.round(Math.sqrt(rms / x.length) * 32767));
}
const N = s => Math.floor(s * SR);

// The shaft quivering after it bites: a buzz that dies away.
function quiver(n, t0, f, amount) {
  const b = new Float32Array(n);
  for (let i = 0; i < n; i++) { const t = i / SR - t0; if (t < 0) continue; b[i] = Math.sin(2 * Math.PI * f * t) * (.55 + .45 * Math.sin(2 * Math.PI * 31 * t)) * env(t, .006, .09) * amount; }
  return b;
}

// ---------------------------------------------------------------- a foe struck
// Every blow on a foe is felt low and thick: a deep punch, the meat of the body taking it and a short wet
// slap, no bright click on the front (a sharp little crack is what made the hits sound like a balloon)
// and no low tone left wavering after it. Bigger blows add weight underneath, not edge on top.
// `heavy` 0..1 grows it from the plain arrow to the focused one.
function hit(name, seed, len, heavy) {
  const r = rng(seed), n = N(len), x = new Float32Array(n), br = brown(r);
  const punch = glide(n, 150 - 20 * heavy, 46 - 8 * heavy, .05 + .03 * heavy), sub = glide(n, 72, 32, .2);
  const q = quiver(n, .005, 112 - 12 * heavy, .09);
  const meat = new Biquad("lp", 1100, .7), slap = new Biquad("bp", 380, 1.2), squelch = new Biquad("bp", 900, 1.2), whoomp = new Biquad("bp", 190, 1);
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    squelch.set(260 + 640 * Math.exp(-t / .03), 1.2);
    let v = punch[i] * env(t, .001, .09 + .06 * heavy) * 1.2 + meat.run(br() * .8 + w * .4) * env(t, .0012, .045 + .03 * heavy) * 1.8
      + slap.run(w) * env(t, .001, .03) * 1.3 + squelch.run(w) * env(t, .003, .045) * .7 + q[i];
    if (heavy > 0) v += (sub[i] * env(t, .003, .13) * 1.1 + whoomp.run(w) * env(t, .006, .1) * 1.4) * heavy;
    x[i] = sat(v, 1.8);
  }
  finish(name, dense(reverb(x, .08 + .04 * heavy, .62 + .06 * heavy, .5), 1.3 + .2 * heavy), .85);
}

// A skill's shaft going home in a foe: a heavy blow driven deep, the body crushed round it, a soft boom of
// air thrown off it and a crunch, all of it low.
function smite() {
  const r = rng(131), n = N(1.2), x = new Float32Array(n), br = brown(r), br2 = brown(r);
  const sub = glide(n, 112, 34, .12), punch = glide(n, 160, 50, .04);
  const body = new Biquad("lp", 2400, .7), whoomp = new Biquad("bp", 200, 1), squelch = new Biquad("bp", 700, 1.2), crunch = new Biquad("bp", 1200, 1), rum = new Biquad("lp", 150, .7);
  const grit = crackle(n, r, t => 900 * Math.exp(-t / .06), .0006);
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    body.set(300 + 2100 * Math.exp(-t / .05), .7); squelch.set(200 + 500 * Math.exp(-t / .04), 1.2);
    const v = sub[i] * env(t, .002, .2) * 1.3 + punch[i] * env(t, .001, .07) * 1 + body.run(br() * .8 + w * .5) * env(t, .002, .08) * 2
      + whoomp.run(w) * env(t, .01, .14) * 1.6 + squelch.run(w) * env(t, .005, .08) * .8 + crunch.run(grit[i]) * .7 + rum.run(br2()) * env(t, .03, .2) * .9;
    x[i] = sat(v, 1.7);
  }
  finish("Smite", dense(reverb(x, .15, .72, .45), 1.7), .88);
}

// 1 Pierce going through a foe: the punch of it going in, the body torn open as the shaft drives through
// and out, and the rush of it carrying on behind.
function pierceHit() {
  const r = rng(137), n = N(.95), x = new Float32Array(n), br = brown(r);
  const punch = glide(n, 145, 42, .05);
  const meat = new Biquad("lp", 1000, .7), tear = new Biquad("bp", 1800, 1.5), slap = new Biquad("bp", 420, 1.2), rush = new Biquad("bp", 700, 1.1);
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    tear.set(500 + 1300 * Math.exp(-t / .09), 1.5); rush.set(300 + 400 * Math.exp(-(t - .1) / .15), 1.1);
    const v = punch[i] * env(t, .001, .12) * 1.3 + meat.run(br() * .8 + w * .4) * env(t, .0015, .06) * 1.8 + slap.run(w) * env(t, .001, .03) * 1.1
      + tear.run(w) * env(t, .006, .14) * 1.6 + rush.run(w) * bell(t, .14, .09) * .8;
    x[i] = sat(v, 1.7);
  }
  finish("PierceHit", dense(reverb(x, .16, .78, .4), 1.5), .86);
}

// A foe brought down by the archer: its body bursting wet and heavy, slumping to the ground with a thump,
// and what is left of it spattering round. Short and thick, no tone sliding down under it.
function fell() {
  const r = rng(149), n = N(.95), x = new Float32Array(n), br = brown(r);
  const thump = glide(n, 92, 38, .06, .06);
  const burst = new Biquad("bp", 650, 1), wet = new Biquad("lp", 750, .7), splat = new Biquad("lp", 950, .7);
  const drops = crackle(n, r, t => t < .1 ? 0 : 60 * Math.exp(-(t - .1) / .22), .003);
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    burst.set(220 + 430 * Math.exp(-t / .05), 1);
    let v = burst.run(w) * env(t, .006, .08) * 2 + wet.run(br() * .9 + w * .3) * env(t, .004, .11) * 1.8 + splat.run(drops[i]) * .9;
    if (t >= .06) v += thump[i] * env(t - .06, .003, .14) * 1.2;
    x[i] = sat(v, 1.6);
  }
  finish("Fell", dense(reverb(x, .14, .76, .45), 1.5), .8);
}

// An arrow through a foe's head: the same thick blow as any hit, with a dull knock and crack of bone in
// it and more weight dropping under it, so that it is known at once from a hit on the body. The knock is
// low and short (nothing bright, nothing that pops) and no low tone is left wavering after it.
function headshot() {
  const r = rng(173), n = N(.9), x = new Float32Array(n), br = brown(r);
  const punch = glide(n, 135, 40, .06), sub = glide(n, 66, 30, .22), knock = glide(n, 520, 190, .014), knock2 = glide(n, 380, 150, .016, .05);
  const meat = new Biquad("lp", 1000, .7), crack = new Biquad("bp", 760, 2.2), crack2 = new Biquad("bp", 1250, 1.6), whoomp = new Biquad("bp", 170, 1), slap = new Biquad("bp", 360, 1.2);
  const grit = crackle(n, r, t => t < .01 ? 0 : 1500 * Math.exp(-(t - .01) / .04), .0009);
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    const v = punch[i] * env(t, .001, .13) * 1.3 + sub[i] * env(t, .004, .16) * 1.2 + meat.run(br() * .8 + w * .4) * env(t, .0012, .06) * 1.8
      + slap.run(w) * env(t, .001, .03) * 1.1 + whoomp.run(w) * env(t, .008, .12) * 1.5
      + knock[i] * env(t, .0015, .024) * 1.9 + knock2[i] * env(t - .05, .002, .03) * 1.1 + crack.run(grit[i]) * 3 + crack2.run(grit[i]) * 1.5;
    x[i] = sat(v, 1.9);
  }
  finish("Headshot", dense(reverb(x, .13, .72, .5), 1.6), .9);
}

// Arrow into the earth: a dull thud, grit spraying, the shaft shivering.
function thud() {
  const r = rng(23), n = N(.42), x = new Float32Array(n), br = brown(r);
  const low = glide(n, 95, 44, .06), q = quiver(n, .006, 140, .13);
  const lp = new Biquad("lp", 850, .7), grit = new Biquad("bp", 2600, .8);
  const bits = crackle(n, r, t => 1400 * Math.exp(-t / .05), .0004);
  for (let i = 0; i < n; i++) {
    const t = i / SR;
    x[i] = low[i] * env(t, .001, .06) + lp.run(br()) * env(t, .001, .07) * 1.3 + grit.run(bits[i]) * 1.4 + q[i];
    x[i] = sat(x[i], 1.4);
  }
  finish("Thud", x);
}

// A blazing shaft tearing past: a rushing sweep with fire crackling in it.
function blaze() {
  const r = rng(37), n = N(.75), x = new Float32Array(n), br = brown(r);
  const bp = new Biquad("bp", 600, 1.3), lp = new Biquad("lp", 260, .7), hp = new Biquad("hp", 1800, .7);
  const fire = crackle(n, r, t => 180 * bell(t, .25, .22), .0005);
  for (let i = 0; i < n; i++) {
    const t = i / SR, amp = t < .2 ? (t / .2) ** 2 : Math.exp(-(t - .2) / .16);
    bp.set(520 + 2100 * bell(t, .22, .13), 1.3);
    x[i] = bp.run(r() * 2 - 1) * amp * 2.2 + lp.run(br()) * amp * .7 + hp.run(fire[i]) * amp * .9;
  }
  finish("Blaze", reverb(x, .14, .78, .3), .8);
}

// The storm shaft bursting into its fan: a hard crack, a fiery bloom and the shafts ripping outward.
function split() {
  const r = rng(41), n = N(1.0), x = new Float32Array(n), br = brown(r);
  const hp = new Biquad("hp", 1600, .7), body = new Biquad("lp", 400, .8), low = glide(n, 92, 48, .07);
  const sweeps = [0, .03, .06].map((o, k) => ({ o, f: new Biquad("bp", 2400, 1.1), top: 2600 - 300 * k }));
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    let v = hp.run(w) * env(t, .0002, .005) * 2.2 + Math.sin(2 * Math.PI * 950 * t) * env(t, .0001, .003) * .7;
    body.set(300 + 2600 * env(t, .03, .09), .8);
    v += body.run(br() + w * .3) * env(t, .015, .2) * 1.3;
    v += low[i] * env(t, .002, .09) * .8;
    for (const s of sweeps) { const u = t - s.o; if (u < 0) continue; s.f.set(650 + s.top * Math.exp(-u / .12), 1.1); v += s.f.run(r() * 2 - 1) * (u < .04 ? u / .04 : Math.exp(-(u - .04) / .16)) * .9; }
    x[i] = sat(v, 1.8);
  }
  finish("Split", reverb(x, .2, .82, .3));
}

// An explosion. size 0..1 grows the boom, the rumble and the debris.
function boom(name, seed, len, size, extra) {
  const r = rng(seed), n = N(len), x = new Float32Array(n), br = brown(r), br2 = brown(r);
  const lead = size > .4 ? .03 : 0;
  const sub = glide(n, 120 - 50 * size, 40 - 16 * size, .25 + .35 * size, lead);
  const crack = new Biquad("hp", 1200, .7), body = new Biquad("lp", 3000, .7), rum = new Biquad("lp", 140, .7), deb = new Biquad("bp", 2200, .7), stones = new Biquad("lp", 700, .7);
  const dBody = .2 + .55 * size, dRum = .3 + .9 * size, dSub = .22 + .75 * size;
  const bits = crackle(n, r, t => (500 + 600 * size) * Math.exp(-t / (.22 + .55 * size)), .0005);
  const rocks = crackle(n, r, t => t < .4 ? 0 : 22 * size * Math.exp(-(t - .4) / (.8 * size + .1)), .004);
  let wob = 0, wobT = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR, u = t - lead, w = r() * 2 - 1;
    if (t > wobT) { wobT = t + .08 + r() * .15; wob = .6 + .4 * r(); }
    let v = crack.run(w) * env(t, .0002, .006) * 2.2;
    if (u >= 0) {
      body.set(180 + (3500 + 1500 * size) * Math.exp(-u / (.1 + .2 * size)), .7);
      v += sub[i] * env(u, .003, dSub) * 1.25;
      v += body.run(w * .6 + br() * .8) * env(u, .004, dBody) * 1.6;
      v += rum.run(br2()) * env(u, .04, dRum) * (.9 + .6 * size) * (1 - .35 * size + .35 * size * wob);
      v += deb.run(bits[i]) * .45 + stones.run(rocks[i]) * .9;
    }
    if (extra) v += extra(t, u, r);
    x[i] = sat(v, 1.2 + .5 * size);
  }
  finish(name, reverb(x, .16 + .14 * size, .78 + .1 * size, .4));
}

// The huge blast's second wave: the ground giving way a beat after the strike.
function cataclysmWave() {
  const second = glide(N(5.2), 64, 24, .9, .26); let k = 0;
  return (t, u) => { const v = u > .26 ? second[Math.min(k, second.length - 1)] * env(u - .26, .01, .7) * .8 : 0; k++; return v; };
}

// ---------------------------------------------------------------- the skills: drawn, then let go
// Each a size up on the last and each its own from the first moment, all with weight under them:
// 1 a heavy war bow hauled back, 2 a whirlwind spinning up, 3 a howl rising to the sky over a great heart
// beating, 4 the earth cracking under war drums. No low hum that wavers (it only buzzed like something
// rude) and nothing crackling like fire catching. Each draw swells to the loose, where that skill's own
// release takes over; none of them starts with the plain bow's sound.

// The string coming back: wood and gut creaking, over `t0` to `t1`.
function creak(n, r, t0, t1, amount) {
  const b = new Float32Array(n), c = crackle(n, r, t => (t > t0 && t < t1 ? 70 + 260 * (t - t0) / (t1 - t0) : 0), .0009), f = new Biquad("bp", 1250, 3.2), g = new Biquad("bp", 520, 2);
  for (let i = 0; i < n; i++) { const v = c[i]; b[i] = (f.run(v) * 2.4 + g.run(v) * 1.2) * amount; }
  return b;
}
// Metal under strain singing: inharmonic partials over `base` (Hz), each with a twin a hair apart so it
// shimmers high up, all climbing by `rise` (ratio) over the clip.
function shimmer(n, r, base, rise, ratios) {
  const b = new Float32Array(n), len = n / SR;
  const parts = ratios.map((q, j) => ({ q, a: 0, c: r() * 6.28, amp: 1 / (1 + j * .55), wob: .4 + r() * 1.4, wph: r() * 6.28 }));
  for (let i = 0; i < n; i++) {
    const t = i / SR, p = t / len, k = Math.pow(rise, p * p); let v = 0;
    for (const s of parts) {
      const f = base * s.q * k * (1 + .002 * Math.sin(2 * Math.PI * s.wob * t + s.wph));
      s.a += 2 * Math.PI * f / SR; s.c += 2 * Math.PI * f * 1.0035 / SR;
      v += (Math.sin(s.a) + Math.sin(s.c)) * s.amp;
    }
    b[i] = v;
  }
  return b;
}
// Air drawn in from all round: noise through bands [lo, hi, q, gain] that climb from lo to hi, gusting.
function gather(n, r, bands) {
  const b = new Float32Array(n), len = n / SR;
  const fs = bands.map(([lo, hi, q, g]) => ({ lo, hi, q, g, f: new Biquad("bp", lo, q), gust: .5 + r() * 1.1, ph: r() * 6.28 }));
  for (let i = 0; i < n; i++) {
    const t = i / SR, p = t / len, w = r() * 2 - 1; let v = 0;
    for (const s of fs) { s.f.set(s.lo * Math.pow(s.hi / s.lo, p ** 1.4) * (1 + .1 * Math.sin(2 * Math.PI * s.gust * t + s.ph)), s.q); v += s.f.run(w) * s.g; }
    b[i] = v;
  }
  return b;
}
// Made fuller without being made sharper: brought to full scale and pressed by `drive` (1 leaves it
// nearly as it was), so the bigger skills carry more weight at the same peak.
function dense(x, drive) {
  let m = 0; for (const v of x) m = Math.max(m, Math.abs(v));
  if (m > 0) for (let i = 0; i < x.length; i++) x[i] = sat(x[i] / m, drive);
  return x;
}
// A great drum struck at `at` (seconds), added into b: a deep note falling, the skin's slap and the
// air it pushes. size 0..1.
function drum(b, r, at, size) {
  const s0 = N(at), len = N(.5 + .7 * size), skin = new Biquad("bp", 700 + 300 * (1 - size), 1.3), air = new Biquad("lp", 260, .7);
  let ph = 0;
  for (let k = 0; k < len && s0 + k < b.length; k++) {
    const t = k / SR, w = r() * 2 - 1, f = (44 - 8 * size) + 40 * Math.exp(-t / .045);
    ph += 2 * Math.PI * f / SR;
    b[s0 + k] += (Math.sin(ph) * env(t, .0015, .16 + .22 * size) + skin.run(w) * env(t, .0004, .014) * .55 + air.run(w) * env(t, .001, .05) * .9) * (.55 + .45 * size);
  }
}
// A gulp of air pulled in hard, ending at `at`: a short swell climbing in pitch, cut off.
function gulp(b, r, at, long, lo, hi, amount) {
  const f = new Biquad("bp", lo, 1.6), s0 = N(at - long), s1 = N(at + .03);
  for (let i = Math.max(0, s0); i < s1 && i < b.length; i++) {
    const u = (i - s0) / SR, p = Math.min(1, u / long);
    f.set(lo * Math.pow(hi / lo, p), 1.6);
    b[i] += f.run(r() * 2 - 1) * (u <= long ? p * p * p : Math.exp(-(u - long) / .008)) * amount;
  }
}
// The bowstring let go: its twang (a plucked string at f), the click, the slap of it and a thump through
// the bow. weight 0..1.
function snap(n, r, f, weight) {
  const b = new Float32Array(n), d = Math.max(2, Math.round(SR / f)), line = new Float32Array(d);
  for (let k = 0; k < d; k++) line[k] = r() * 2 - 1;
  const loss = Math.pow(.001, d / (SR * (.07 + .1 * weight))), thump = glide(n, 125 - 40 * weight, 52 - 14 * weight, .025 + .03 * weight);
  const click = new Biquad("hp", 2800, .7), slap = new Biquad("bp", 1500 - 600 * weight, 1.4);
  for (let i = 0, k = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1, nk = (k + 1) % d, v = line[k];
    line[k] = (v + line[nk]) * .5 * loss; k = nk;
    b[i] = v * .55 + click.run(w) * env(t, .0001, .0025) * 1.4 + slap.run(w) * env(t, .0005, .012) * (1.1 + weight) + thump[i] * env(t, .001, .035 + .06 * weight) * (.6 + .9 * weight);
  }
  return b;
}

// The great bow's wood groaning under the draw: slow, heavy stick-slip, lower and denser as it bends,
// over `t0` to `t1`.
function groan(n, r, t0, t1, amount) {
  const b = new Float32Array(n), c = crackle(n, r, t => (t > t0 && t < t1 ? 50 + 220 * ((t - t0) / (t1 - t0)) ** 1.3 : 0), .0018);
  const f = new Biquad("bp", 330, 3.5), g = new Biquad("bp", 760, 3), body = new Biquad("lp", 900, .7);
  for (let i = 0; i < n; i++) { const v = c[i]; b[i] = (f.run(v) * 3 + g.run(v) * 1.6 + body.run(v) * .5) * amount; }
  return b;
}

// 1 Pierce, drawn: not a charge but a strong shot. A heavy war bow hauled back by hand: the grip
// tightening, the arrow sliding over the rest, the wood groaning and the string creaking up to the
// anchor, a dull knock as the hand comes to the cheek, then held hard and still with the bow straining.
// No air rushing in, no ring and no weight swelling under it: those made it sound like a power gathering.
function pierceDraw(len) {
  const r = rng(131), n = N(len), x = new Float32Array(n);
  const pull = Math.min(.55, len * .65);
  const gr = groan(n, r, .02, pull, 1.6), hold = groan(n, r, pull, len, .9), cr = creak(n, r, .04, pull, .6), strain = creak(n, r, pull + .05, len, .35);
  const knock = glide(n, 130, 68, .03, pull);
  const grip = new Biquad("bp", 420, 1), slide = new Biquad("bp", 2200, 1.2), wood = new Biquad("lp", 220, .8), tap = new Biquad("bp", 900, 1.4);
  const thumps = crackle(n, r, t => t < pull ? 18 + 40 * t / pull : 9, .004);
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    let v = gr[i] + hold[i] + cr[i] + strain[i] + grip.run(w) * env(t, .004, .05) * .9 + slide.run(w) * bell(t, pull * .5, pull * .32) * .22 + wood.run(thumps[i]) * 2.4;
    const u = t - pull;
    v += (u >= 0 ? knock[i] * env(u, .002, .05) * .12 : 0) + tap.run(w) * (u >= 0 ? env(u, .001, .012) * .12 : 0);
    x[i] = sat(v, 1.5);
  }
  finish("PierceDraw", dense(reverb(x, .1, .7, .4), 1.3), .75);
}
// 2 Storm, drawn: a whirlwind spinning up. Snatched back, then the air whirls round the archer in great
// turns that come faster and faster, each with a low whump, hot air hissing in on top towards the loose.
function stormDraw(len) {
  const r = rng(137), n = N(len), x = new Float32Array(n), br = brown(r);
  const cr = creak(n, r, 0, .28, 1), snatch = new Biquad("bp", 900, 1.4);
  const whirl = new Biquad("bp", 600, 1.8), whirl2 = new Biquad("bp", 1800, 2.2), low = new Biquad("lp", 170, .8);
  const hot = new Biquad("hp", 1200, .7), hotTop = new Biquad("lp", 6000, .7);
  let turn = 0, ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR, p = t / len, w = r() * 2 - 1;
    turn += 2 * Math.PI * (2.4 + 12.5 * p ** 1.6) / SR;
    const gust = (.5 + .5 * Math.cos(turn)) ** 2.2;
    snatch.set(700 + 2600 * Math.min(1, t / .09), 1.4);
    whirl.set(380 + 900 * p + 420 * Math.sin(turn), 1.8);
    whirl2.set((1200 + 2600 * p) * (1 + .25 * Math.sin(turn + 1)), 2.2);
    let v = snatch.run(w) * env(t, .02, .07) * 1.8 + cr[i] * .7;
    v += whirl.run(w) * (.2 + gust) * 3.2 * (.3 + .7 * p ** 1.3) + whirl2.run(w) * (.3 + gust) * 1.6 * p ** 1.5;
    v += low.run(br()) * (.35 + .65 * gust) * 2.4 * p ** 1.3;
    v += hotTop.run(hot.run(w)) * .55 * p ** 2.6;
    ph += 2 * Math.PI * (40 + 12 * p) / SR;
    x[i] = sat(v, 1.45) + Math.sin(ph) * .13 * p ** 2.4;
  }
  gulp(x, r, len - .005, .14, 600, 4200, .9);
  finish("StormDraw", dense(reverb(x, .16, .78, .3), 1.6), .82);
}
// 3 Rain, drawn: raised to the sky. The wind howls up over it, higher and higher, a golden ring shines
// out over the howl, and under it a great heart beats three times, harder and quicker each time.
function rainDraw(len) {
  const r = rng(139), n = N(len), x = new Float32Array(n), br = brown(r);
  const cr = creak(n, r, 0, .3, .9), rum = new Biquad("lp", 100, .8);
  const howl = new Biquad("bp", 420, 14), howl2 = new Biquad("bp", 630, 12), breath = new Biquad("bp", 900, 1.2);
  const air = gather(n, r, [[1800, 9000, 2, .8], [500, 2400, 1.5, .5]]);
  const ring = shimmer(n, r, 1050, 1.35, [1, 1.5, 2.08, 2.74, 3.6]);
  const heart = new Float32Array(n);
  // Three beats, each a lub and a dub, sooner and harder each time; placed by the share of the draw.
  [[.02, .3, .16], [.5, .55, .14], [.77, .85, .12]].forEach(([at, size, gap]) => { drum(heart, r, at * len, size); drum(heart, r, at * len + gap, size * .75); });
  let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR, p = t / len, w = r() * 2 - 1, f = 420 * Math.pow(3.6, p ** 1.25);
    howl.set(f, 14); howl2.set(f * 1.5, 12); breath.set(f * .9, 1.2);
    const v = cr[i] * .7 + howl.run(w) * 9 * p ** 1.1 + howl2.run(w) * 5 * p ** 1.4 + breath.run(w) * 1.2 * p ** 1.5 + air[i] * 1.6 * p ** 1.5
      + ring[i] * .065 * p ** 1.8 + rum.run(br()) * 1.6 * p * p + heart[i] * (.35 + 1.1 * p);
    ph += 2 * Math.PI * (36 + 8 * p) / SR;
    x[i] = sat(v, 1.3) + Math.sin(ph) * .14 * p ** 2.3;
  }
  gulp(x, r, len - .005, .3, 500, 6000, 1.1);
  finish("RainDraw", dense(reverb(x, .3, .88, .28), 1.8), .86);
}
// 4 Ultimate, drawn: the earth itself. It rumbles and grinds and cracks open under the archer, the great
// bow groans, war drums beat faster and harder to the loose, and the whole field's air is dragged in low.
function ultimateDraw(len) {
  const r = rng(149), n = N(len), x = new Float32Array(n), br = brown(r), br2 = brown(r);
  const gr = groan(n, r, 0, len * .95, 1), grind = new Biquad("lp", 90, .8), deep = new Biquad("lp", 55, .7);
  const rocks = crackle(n, r, t => 3 + 30 * (t / len) ** 1.6, .006), crack = new Biquad("lp", 1100, .8), crack2 = new Biquad("bp", 260, 1.4);
  const gr2 = crackle(n, r, t => 30 + 220 * (t / len) ** 1.5, .002), grit = new Biquad("bp", 420, 1.1);
  const air = gather(n, r, [[150, 1100, 1.1, 1], [500, 3200, 1.5, .7]]);
  // Eight beats coming faster and harder to the loose, placed by the share of the draw.
  const beats = [0, .278, .489, .65, .767, .85, .911, .956], war = new Float32Array(n);
  beats.forEach((at, k) => drum(war, r, at * len + .01, .2 + .8 * (k / (beats.length - 1)) ** 1.2));
  let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR, p = t / len;
    const v = gr[i] * .9 + grind.run(br()) * (.3 + 2.6 * p * p) + deep.run(br2()) * (.5 + 2 * p) + crack.run(rocks[i]) * 2.2 + crack2.run(rocks[i]) * 2.4
      + grit.run(gr2[i]) * .8 * (.2 + .8 * p) + air[i] * 1.9 * p ** 1.5 + war[i] * (.5 + .7 * p);
    ph += 2 * Math.PI * (30 + 14 * p) / SR;
    x[i] = sat(v, 1.25) + Math.sin(ph) * .2 * p ** 1.8;
  }
  gulp(x, r, len - .005, .45, 220, 5000, 1.3);
  finish("UltimateDraw", dense(reverb(x, .3, .9, .32), 2.2), .9);
}

// 1 Pierce let go: a heavy string's crack, a deep punch through the bow, the air ripped open and a hard
// whistle driving away down the line.
function pierceLoose() {
  const r = rng(211), n = N(1.1), x = new Float32Array(n), br = brown(r);
  const s = snap(n, r, 105, .85), punch = glide(n, 104, 40, .06);
  const rip = new Biquad("bp", 2200, 1.5), zip = new Biquad("bp", 3000, 6), crack = new Biquad("hp", 2500, .7), body = new Biquad("lp", 240, .8);
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    rip.set(700 + 1600 * Math.exp(-t / .1), 1.5); zip.set(1200 + 1900 * Math.exp(-t / .15), 6);
    const v = s[i] + rip.run(w) * env(t, .004, .18) * 2.2 + zip.run(w) * env(t, .006, .22) * 3.2 + crack.run(w) * env(t, .0002, .006) * 1.1 + body.run(br()) * env(t, .004, .14) * 1.3;
    x[i] = sat(v, 1.5) + punch[i] * env(t, .002, .2) * .6;
  }
  finish("PierceLoose", dense(reverb(x, .18, .82, .3), 1.6), .88);
}

// A rain shaft coming down into the earth: a deep thump into the ground, the earth punched and crunched,
// the fire going up with a soft whumpf (no sharp crack: that made it pop like a balloon), and clods
// falling back. Three of them, so a volley never repeats itself.
function rainHit(name, seed) {
  const r = rng(seed), n = N(1.15), x = new Float32Array(n), br = brown(r);
  const thump = glide(n, 88 + 16 * r(), 34 + 4 * r(), .07);
  const earth = new Biquad("lp", 800 + 300 * r(), .8), whumpf = new Biquad("bp", 240 + 60 * r(), 1.2), crunch = new Biquad("bp", 1500 + 500 * r(), 1.1), dirt = new Biquad("lp", 2400, .7);
  const grit = crackle(n, r, t => 2400 * Math.exp(-t / .05), .0005);
  const clods = crackle(n, r, t => t < .1 ? 0 : 70 * Math.exp(-(t - .1) / .25), .003);
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    const v = earth.run(br() * .9 + w * .35) * env(t, .003, .09) * 2.4 + whumpf.run(w) * env(t, .009, .17) * 2.6 + crunch.run(grit[i]) * 1.1 + dirt.run(clods[i]) * 1;
    x[i] = sat(v, 1.5) + thump[i] * env(t, .002, .15) * .85;
  }
  finish(name, dense(reverb(x, .2, .84, .35), 1.6), .85);
}

// 2 Storm let go: a heavy snap and a hot roar thrown out ahead, the shaft ripping the air.
function stormLoose() {
  const r = rng(223), n = N(1.3), x = new Float32Array(n), br = brown(r);
  const s = snap(n, r, 130, .5), roar = new Biquad("bp", 700, 1.1), body = new Biquad("lp", 380, .8), rip = new Biquad("bp", 2400, 2);
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    roar.set(500 + 2300 * bell(t, .06, .09) + 400 * Math.exp(-t / .4), 1.1); rip.set(3200 - 1600 * Math.min(1, t / .35), 2);
    x[i] = sat(s[i] + roar.run(w) * env(t, .012, .26) * 2.6 + body.run(br() + w * .3) * env(t, .01, .3) * 1.4 + rip.run(w) * env(t, .006, .18) * 1.6, 1.6);
  }
  finish("StormLoose", dense(reverb(x, .2, .82, .3), 1.4), .89);
}
// 3 Rain let go up into the sky: a deep snap, a rush climbing away, a whistle going on high, and all of
// it heard again off the hills.
function rainLoose() {
  const r = rng(227), n = N(2.0), x = new Float32Array(n), br = brown(r);
  const s = snap(n, r, 100, .75), rush = new Biquad("bp", 500, 1.2), hiss = new Biquad("bp", 3000, 2.5), whistle = new Biquad("bp", 2600, 9), body = new Biquad("lp", 260, .8);
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    rush.set(400 + 3400 * (1 - Math.exp(-t / .12)) * Math.exp(-t / 1.2), 1.2);
    hiss.set(2600 + 3000 * (1 - Math.exp(-t / .15)), 2.5);
    whistle.set(2900 - 700 * (1 - Math.exp(-t / .5)), 9);
    x[i] = sat(s[i] + rush.run(w) * env(t, .02, .32) * 2.4 + hiss.run(w) * env(t, .03, .4) * 1.2 + whistle.run(w) * env(t, .05, .55) * 3.5 + body.run(br()) * env(t, .006, .18) * 1.2, 1.5);
  }
  const d = N(.32);
  for (let i = n - 1; i >= d; i--) x[i] += x[i - d] * .28;
  finish("RainLoose", dense(reverb(x, .3, .88, .28), 1.7), .89);
}
// 4 Ultimate let go: the great string's snap, the air breaking twice, a boom that shakes the ground and a
// roar ripping away into the distance.
function sonic() {
  const r = rng(59), n = N(2.8), x = new Float32Array(n), br = brown(r), br2 = brown(r);
  const s = snap(n, r, 72, 1), boomTone = glide(n, 88, 30, .2);
  const roar = new Biquad("bp", 3000, .9), low = new Biquad("lp", 180, .7), smooth = new Biquad("lp", 9000, .7), tear = new Biquad("bp", 1500, 1.5), rum = new Biquad("lp", 110, .8);
  const nwave = (t, at, a) => { const u = t - at; return u < 0 || u > .0045 ? 0 : a * (1 - 2 * u / .0045); };
  let grain = 0, next = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    if (t > next) { next = t + .004 + r() * .01; grain = r(); }
    roar.set(380 + 3400 * Math.exp(-t / .5), .9);
    const v = s[i] * .8 + smooth.run(nwave(t, .004, 1.5) + nwave(t, .09, 1.2)) + roar.run(w) * env(t, .006, .6) * 1.8 + tear.run(w) * grain * env(t, .01, .35) * 1.4
      + low.run(br()) * env(t, .01, .55) * 1.1 + rum.run(br2()) * env(t, .05, 1.1) * 1.3;
    x[i] = sat(v, 1.8) + boomTone[i] * env(t, .003, .45) * .55;
  }
  finish("Sonic", dense(reverb(x, .28, .9, .3), 2.6));
}

// The focused shot: the string slapping hard and a thin, hot whistle running out ahead.
function focus() {
  const r = rng(83), n = N(.5), x = new Float32Array(n);
  const low = glide(n, 105, 58, .03), click = new Biquad("hp", 3000, .7), whistle = new Biquad("bp", 2800, 6), sizzle = new Biquad("hp", 5200, .7);
  const fire = crackle(n, r, t => 260 * Math.exp(-t / .12), .0004);
  for (let i = 0; i < n; i++) {
    const t = i / SR, w = r() * 2 - 1;
    whistle.set(1350 + 1500 * Math.exp(-t / .16), 6);
    x[i] = low[i] * env(t, .001, .04) * .8 + click.run(w) * env(t, .0002, .003) * 1.2 + whistle.run(w) * env(t, .012, .17) * 3.2 + sizzle.run(w + fire[i]) * env(t, .004, .1) * .35;
  }
  finish("Focus", reverb(x, .12, .75, .3), .8);
}

hit("Thunk", 11, .55, 0); hit("ThunkHeavy", 13, .8, 1); headshot(); smite(); pierceHit(); fell();
thud(); blaze(); split();
boom("Blast", 101, 1.7, .15);
boom("Crown", 103, 2.9, .55);
boom("Cataclysm", 107, 5.2, 1, cataclysmWave());
focus();
// Each skill drawn for as long as its cast, then let go with its own sound.
pierceDraw(.85); stormDraw(1.6); rainDraw(2); ultimateDraw(2.6);
pierceLoose(); stormLoose(); rainLoose(); sonic();
rainHit("RainHit1", 301); rainHit("RainHit2", 307); rainHit("RainHit3", 311);
