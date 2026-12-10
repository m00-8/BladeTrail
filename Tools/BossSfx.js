// Procedural sounds for the succubus queen's court. Usage: node Tools/BossSfx.js Assets/Foes/Resources/TrailSounds
// Everything is built from four things: a low thump that drops and is gone (never a held, wavering
// tone), filtered air, struck metal or crystal as sets of decaying partials, and clouds of small
// cracks. Nothing is a bare click: every sharp part has a body under it.
const fs = require("fs"), path = require("path");
const SR = 44100, out = process.argv[2];
if (!out) throw new Error("output folder?");
function rng(seed) { let s = seed >>> 0 || 1; return () => { s ^= s << 13; s >>>= 0; s ^= s >>> 17; s ^= s << 5; s >>>= 0; return s / 4294967296; }; }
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
const N = s => Math.floor(s * SR);
const lerp = (a, b, t) => a + (b - a) * Math.min(1, Math.max(0, t));
function finish(name, x, peak = .89, drive = 1.3) {
  const hp = new Biquad("hp", 24, .7); let m = 0;
  for (let i = 0; i < x.length; i++) m = Math.max(m, Math.abs(x[i]));
  for (let i = 0; i < x.length; i++) x[i] = hp.run(sat(x[i] / (m || 1), drive));
  const fade = N(.004), tail = N(.04);
  for (let i = 0; i < fade; i++) x[i] *= i / fade;
  for (let i = 0; i < tail; i++) x[x.length - 1 - i] *= i / tail;
  m = 0; let sum = 0;
  for (const v of x) { m = Math.max(m, Math.abs(v)); sum += v * v; }
  const g = peak / (m || 1), data = Buffer.alloc(x.length * 2);
  for (let i = 0; i < x.length; i++) data.writeInt16LE(Math.round(Math.max(-1, Math.min(1, x[i] * g)) * 32767), i * 2);
  const h = Buffer.alloc(44);
  h.write("RIFF", 0); h.writeUInt32LE(36 + data.length, 4); h.write("WAVE", 8); h.write("fmt ", 12); h.writeUInt32LE(16, 16);
  h.writeUInt16LE(1, 20); h.writeUInt16LE(1, 22); h.writeUInt32LE(SR, 24); h.writeUInt32LE(SR * 2, 28); h.writeUInt16LE(2, 32); h.writeUInt16LE(16, 34);
  h.write("data", 36); h.writeUInt32LE(data.length, 40);
  fs.writeFileSync(path.join(out, name + ".wav"), Buffer.concat([h, data]));
  console.log(name.padEnd(12), (x.length / SR).toFixed(2) + "s", "rms", (Math.sqrt(sum / x.length) * g).toFixed(3));
}

// A low thump: a sine that falls from fHi to fLo in `drop` seconds and dies in `decay`.
function thump(x, at, fHi, fLo, drop, decay, gain) {
  let ph = 0; const s = N(at);
  for (let i = s; i < x.length; i++) {
    const t = (i - s) / SR; if (t > decay * 9) break;
    ph += 2 * Math.PI * (fLo + (fHi - fLo) * Math.exp(-t / drop)) / SR;
    x[i] += (Math.sin(ph) + .3 * Math.sin(ph * 2)) * env(t, .004, decay) * gain;
  }
}
// Struck metal or crystal: partials as [frequency, level, decay].
function ring(x, at, partials, gain, attack = .005, tune = 1) {
  const s = N(at);
  for (const [f, a, d] of partials) {
    const w = 2 * Math.PI * f * tune / SR;
    for (let i = s; i < x.length; i++) { const t = (i - s) / SR; if (t > d * 8) break; x[i] += Math.sin(w * (i - s)) * env(t, attack, d) * a * gain; }
  }
}
// Noise through a filter that may move: shape(t) is its loudness, tone(t) its frequency.
function air(x, at, dur, seed, type, tone, q, shape, gain) {
  const r = rng(seed), f = new Biquad(type, 500, q), s = N(at), e = Math.min(x.length, s + N(dur));
  for (let i = s; i < e; i++) { const t = (i - s) / SR; if ((i - s) % 16 === 0) f.set(tone(t), q); x[i] += f.run(r() * 2 - 1) * shape(t) * gain; }
}
// A cloud of small things: each a short burst of filtered noise with a ping in it.
function cloud(x, at, span, count, seed, fLo, fHi, gain, early = 1.6, ping = .5) {
  const r = rng(seed);
  for (let k = 0; k < count; k++) {
    const t0 = at + span * Math.pow(r(), early), f = fLo * Math.pow(fHi / fLo, r()), d = .02 + .09 * r(), g = gain * (.4 + .6 * r());
    air(x, t0, d * 5, 1000 + seed * 31 + k, "bp", () => f, 1.2, t => env(t, .002, d * .5), g * 1.6);
    ring(x, t0, [[f * 1.7, ping, d], [f * 2.63, ping * .5, d * .7]], g, .002);
  }
}
const DEEP = f => [[f * .5, .9, 1.5], [f, 1, 1.05], [f * 1.2, .6, .8], [f * 1.5, .35, .55], [f * 2, .5, .5], [f * 2.67, .22, .32], [f * 3, .2, .26], [f * 4.2, .12, .18]];
const GLASS = f => [[f, 1, .42], [f * 1.5, .5, .34], [f * 2.01, .4, .26], [f * 3, .2, .16]];
const IRON = f => [[f, 1, .1], [f * 2.38, .7, .08], [f * 3.61, .5, .06], [f * 5.18, .32, .045], [f * 6.73, .2, .035]];

// A woman's voice without words: a soft pulse and a little breath through three formants. `note(t)` is
// its pitch in Hz and `open(t)` how far the mouth is open, 0 an "oo", .5 an "oh", 1 an "ah". It wavers
// as a singer does once a note is held, and never sits dead on its pitch.
const VOWEL = [[[330, 60, 1], [800, 90, .22], [2650, 150, .03]], [[480, 70, 1], [880, 90, .4], [2700, 150, .05]], [[800, 90, 1], [1200, 110, .6], [2800, 150, .13]]];
function voice(x, at, dur, seed, note, open, shape, gain, o = {}) {
  const r = rng(seed), s = N(at), e = Math.min(x.length, s + N(dur));
  const form = [0, 1, 2].map(() => new Biquad("bp", 500, 5)), level = [1, 0, 0], tilt = new Biquad("lp", o.tilt || 1500, .6);
  const rate = (o.rate || 5.3) + r() * .7, depth = o.vib === undefined ? .011 : o.vib, after = o.after === undefined ? .22 : o.after, breath = o.breath === undefined ? .12 : o.breath;
  let ph = r(), wob = r() * 6.28, drift = 0;
  for (let i = s; i < e; i++) {
    const t = (i - s) / SR;
    if ((i - s) % 32 === 0) {
      const k = Math.min(1.999, Math.max(0, open(t) * 2)), lo = Math.floor(k), mixv = k - lo;
      for (let j = 0; j < 3; j++) {
        const A = VOWEL[lo][j], B = VOWEL[lo + 1][j], f = A[0] + (B[0] - A[0]) * mixv, bw = A[1] + (B[1] - A[1]) * mixv;
        form[j].set(f, f / bw); level[j] = A[2] + (B[2] - A[2]) * mixv;
      }
    }
    drift = drift * .9996 + (r() - .5) * .00035;
    wob += 2 * Math.PI * rate / SR;
    const f0 = note(t) * (1 + depth * Math.min(1, Math.max(0, (t - after) / .35)) * Math.sin(wob) + drift), dt = f0 / SR;
    ph += dt; if (ph >= 1) ph -= 1;
    let saw = 2 * ph - 1;
    if (ph < dt) { const u = ph / dt; saw -= u + u - u * u - 1; } else if (ph > 1 - dt) { const u = (ph - 1) / dt; saw -= u * u + u + u + 1; }
    const src = tilt.run(saw) + (r() * 2 - 1) * breath * (.6 + .4 * Math.cos(2 * Math.PI * ph));
    let y = 0;
    for (let j = 0; j < 3; j++) y += form[j].run(src) * level[j];
    x[i] += y * shape(t) * gain;
  }
}
// Several of them on each note, none quite together.
function choir(x, at, dur, seed, notes, open, shape, gain, o = {}) {
  const r = rng(seed * 7 + 3), per = o.per || 2;
  notes.forEach((n, k) => {
    for (let d = 0; d < per; d++) {
      const off = 1 + (r() - .5) * .011, late = .03 * r();
      voice(x, at + late, dur - late, seed + 31 * k + 211 * d, typeof n === "function" ? t => n(t) * off : () => n * off, open, shape, gain / per, o);
    }
  });
}
// The court's own echo: a long dark hall. Returns a new buffer the same length.
function hall(x, wet = .5, room = .86, damp = .4) {
  const combs = [1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617].map(d => ({ buf: new Float32Array(d), i: 0, f: 0 }));
  const alls = [556, 441, 341, 225].map(d => ({ buf: new Float32Array(d), i: 0 })), y = new Float32Array(x.length);
  for (let n = 0; n < x.length; n++) {
    const inp = x[n] * .015; let s = 0;
    for (const c of combs) { const o = c.buf[c.i]; c.f = o * (1 - damp) + c.f * damp; c.buf[c.i] = inp + c.f * room; c.i = (c.i + 1) % c.buf.length; s += o; }
    for (const al of alls) { const o = al.buf[al.i]; al.buf[al.i] = s + o * .5; s = o - s; al.i = (al.i + 1) % al.buf.length; }
    y[n] = x[n] + s * wet;
  }
  return y;
}
const HZ = { A2: 110, D3: 146.83, F3: 174.61, A3: 220, Bb3: 233.08, "C#4": 277.18, D4: 293.66, E4: 329.63, F4: 349.23, G4: 392, A4: 440, Bb4: 466.16, "C#5": 554.37, D5: 587.33, E5: 659.26, F5: 698.46 };

// ---- the seal
// A gong struck soft and far down: the low of it at once, the middle a moment after, and the high
// shimmer swelling late. It has no struck edge, so it is never a chime; and its low is one note alone,
// with nothing near it to beat against, so nothing down there wavers.
function gong(x, at, f, gain, bloom = 1) {
  ring(x, at, [[f, .7, .5]], gain, .02);
  ring(x, at, [[f * 2.09, .6, .6], [f * 2.76, .5, .52], [f * 3.41, .36, .45], [f * 4.23, .26, .4]], gain * bloom, .09);
  ring(x, at, [[f * 5.37, .2, .36], [f * 6.71, .15, .3], [f * 8.2, .11, .26], [f * 10.3, .07, .22]], gain * bloom, .22);
}
// A bowl of oil taking fire: the rush of it going up, the body of the flame after, and it spitting as it settles.
function flare(x, at, seed, size) {
  air(x, at, .5, seed, "bp", t => 380 + 1500 * bell(t, .07, .07), .8, t => env(t, .035, .1), 2.4 * size);
  air(x, at, 1.4, seed + 1, "lp", t => 240 + 700 * Math.exp(-t / .25), .7, t => env(t, .05, .4), 1.9 * size);
  air(x, at, 1.2, seed + 3, "bp", t => 700 + 500 * Math.exp(-t / .3), .7, t => env(t, .06, .3), 1.5 * size);
  const r = rng(seed + 2);
  for (let k = 0; k < 16; k++) {
    const t0 = at + .06 + 1.0 * Math.pow(r(), 1.5);
    air(x, t0, .05, seed * 7 + k, "bp", () => 1500 + 2500 * r(), 1.4, t => env(t, .001, .011), .6 * size * Math.exp(-(t0 - at) / .6));
  }
}
// A point of the star catches, one sound for each of the five. Each is the seal struck like a slab of
// stone, the two bowls beside the point taking fire, and a gong under them. The gong steps down from
// point to point and the fire grows; from the second the line just walked hisses alight behind it, from
// the third the chains that hold the heart shiver, and the ground begins to growl as the star closes.
[110, 103.8, 98, 92.5, 82.4].forEach((f, k) => {
  const step = k / 4, x = new Float32Array(N(2.3 + .25 * step));
  thump(x, 0, 96, 38, .05, .2 + .06 * step, 1.2);
  thump(x, 0, 190, 95, .02, .05, .5);
  air(x, 0, .12, 300 + k, "lp", () => 700, .7, t => env(t, .003, .03), .8);
  flare(x, .03, 310 + 10 * k, .8 + .45 * step);
  flare(x, .12, 360 + 10 * k, .7 + .45 * step);
  gong(x, .01, f, .42 + .1 * step, .8 + .5 * step);
  if (k > 0) air(x, .02, .6, 420 + k, "bp", t => 3600 - 2300 * Math.min(1, t / .55), 2.0, t => bell(t, .22, .2), .3 + .1 * step);
  if (k > 1) for (let j = 0; j < k + 1; j++) {
    const t0 = .3 + .12 * j + .03 * (j % 2);
    ring(x, t0, IRON(340 + 70 * ((j * 3) % 5)), .1 + .03 * step, .002);
    thump(x, t0, 150, 90, .02, .03, .06);
  }
  if (k > 0) air(x, 0, 2.2, 440 + k, "lp", () => 115, .9, t => env(t, .3, .45), .4 * step);
  finish("SealLit" + (k + 1), x, .8 + .1 * step, 1.3 + .2 * step);
});
{ // The star wakes to what was carried in: breath drawn across the floor, embers stirring, and the gong far off.
  const x = new Float32Array(N(2.4));
  air(x, 0, 1.6, 461, "bp", t => 420 + 900 * Math.min(1, t / 1.1) ** 2, 1.4, t => bell(t, .7, .42), 1.7);
  air(x, .2, 2.0, 462, "lp", () => 180, .8, t => env(t, .5, .45), .7);
  gong(x, .75, 110, .34, .7);
  thump(x, .75, 84, 40, .05, .2, .7);
  const r = rng(463);
  for (let k = 0; k < 10; k++) { const t0 = .5 + 1.2 * r(); air(x, t0, .05, 470 + k, "bp", () => 1700 + 2200 * r(), 1.4, t => env(t, .001, .012), .22); }
  finish("SealWake", x, .7, 1.2);
}
{ // The star goes out: a breath of ash and a dull knock.
  const x = new Float32Array(N(.9));
  air(x, 0, .8, 21, "bp", t => 2600 - 2000 * Math.min(1, t / .6), 1.3, t => env(t, .03, .22), 1.0);
  thump(x, .03, 80, 44, .05, .12, .8);
  ring(x, .03, [[196, 1, .3], [233, .5, .22]], .22);
  finish("SealBreak", x, .7);
}
{ // A chain parts: the link cracking through, the dead weight of iron on stone, and the loose end
  // dragging down after it. Low iron, nothing that pings.
  const x = new Float32Array(N(1.0));
  thump(x, 0, 118, 46, .04, .13, 1.4);
  air(x, 0, .12, 31, "bp", () => 1700, .9, t => env(t, .002, .022), 1.3);
  air(x, 0, .25, 32, "lp", () => 900, .7, t => env(t, .003, .05), 1.0);
  ring(x, 0, IRON(176), .55, .002); ring(x, .004, IRON(117), .4, .002);
  [.1, .17, .25, .34, .46].forEach((t, k) => { ring(x, t, IRON(230 + 45 * ((k * 3) % 5)), .2 - .03 * k, .002); thump(x, t, 130, 70, .02, .04, .3 - .04 * k); air(x, t, .06, 33 + k, "bp", () => 1300, 1.1, u => env(u, .002, .014), .35 - .05 * k); });
  air(x, .08, .6, 39, "bp", t => 800 - 300 * Math.min(1, t / .5), 1.2, t => bell(t, .2, .18), .5);
  air(x, .02, .9, 40, "lp", () => 140, .8, t => env(t, .04, .22), .8);
  finish("ChainSnap", x, .84, 1.4);
}
{ // The seal gives way: the ground growling up, air drawn in, a heart beating faster and faster, and
  // out of the floor women's voices rising, closed at first and opening as they come.
  let x = new Float32Array(N(2.15));
  air(x, 0, 2.1, 41, "lp", () => 130, .9, t => (t / 2) ** 2 * 2.4, 1.5);
  air(x, 0, 2.1, 42, "bp", t => 220 + 1100 * (t / 2) ** 2, 1.4, t => (t / 2) ** 1.6, .8);
  [0, .46, .86, 1.18, 1.43, 1.62, 1.76, 1.87, 1.95].forEach((t, k) => { thump(x, t, 82, 42, .04, .11, .6 + .1 * k); thump(x, t + .11, 66, 40, .03, .08, .32 + .05 * k); });
  const up = (a, b) => t => a * Math.pow(b / a, Math.min(1, t / 1.95) ** 1.5);
  choir(x, 0, 2.1, 43, [up(HZ.A3, HZ.D4), up(HZ.D4, HZ.F4), up(HZ.F4, HZ.A4), up(HZ.A4, HZ.D5)], t => .1 + .9 * Math.min(1, t / 1.9) ** 2, t => Math.min(1, t / 1.95) ** 1.7, 1.5, { per: 3, vib: .008, after: .5, breath: .2 });
  x = hall(x, .35);
  finish("SummonBuild", x, .86, 1.3);
}
{ // The heart bursts: a great low blow and the air of it, what it was made of coming down in dull
  // pieces, and every voice in the court let out at once on one dark chord that sinks as it dies.
  let x = new Float32Array(N(3.4));
  thump(x, 0, 112, 30, .1, .48, 1.9);
  thump(x, 0, 210, 90, .02, .06, .7);
  air(x, 0, 1.2, 51, "lp", t => 3000 * Math.exp(-t / .25) + 300, .7, t => env(t, .004, .28), 1.6);
  cloud(x, .02, .8, 34, 52, 420, 2400, .34, 1.4, .12);
  ring(x, 0, [[73.4, .8, .9]], .5, .02);
  const sink = f => t => f * Math.pow(2, -Math.max(0, t - .5) * .45 / 12);
  choir(x, .01, 3.0, 54, [sink(HZ.D4), sink(HZ.F4), sink(HZ.A4), sink(HZ.D5), sink(HZ.E5)], t => 1 - .45 * Math.min(1, t / 2.2), t => env(t, .05, 9) * Math.min(1, Math.max(0, (2.9 - t) / 1.9)) ** 1.6, 1.25, { per: 3, tilt: 2100, after: .15 });
  air(x, .05, 2.6, 53, "lp", () => 150, .8, t => env(t, .1, .7), 1.2);
  x = hall(x, .5);
  finish("HeartBurst", x, .94, 1.6);
}
{ // Her wings thrown open: leather cracking taut with a wall of air behind it, the court's voices
  // answering higher than before, and one voice over them that is her own, let out like a breath.
  let x = new Float32Array(N(3.0));
  air(x, 0, .3, 61, "bp", () => 900, .9, t => env(t, .005, .07), 2.4);
  thump(x, 0, 94, 32, .07, .3, 1.7);
  thump(x, 0, 180, 86, .02, .05, .6);
  air(x, 0, 1.5, 62, "bp", t => 260 + 900 * bell(t, .16, .14), 1.1, t => bell(t, .2, .2) + .3 * env(t - .3, .1, .45), 2.6);
  air(x, 0, 1.6, 63, "lp", () => 200, .8, t => env(t, .03, .45), 1.4);
  choir(x, .04, 2.6, 64, [HZ.F4, HZ.A4, HZ.D5, HZ.F5], t => .9 - .4 * Math.min(1, t / 2), t => env(t, .09, 9) * Math.min(1, Math.max(0, (2.5 - t) / 1.6)) ** 1.5, .8, { per: 3, tilt: 2000 });
  voice(x, .3, 1.7, 65, t => HZ.A4 * Math.pow(2, (-4 * Math.min(1, t / 1.3) ** 1.4) / 12), t => 1 - .5 * Math.min(1, t / 1.5), t => env(t, .12, 9) * Math.min(1, Math.max(0, (1.6 - t) / 1.1)) ** 1.3, .7, { breath: .5, vib: .006, after: .6, tilt: 1900 });
  x = hall(x, .5);
  finish("WingBurst", x, .92, 1.5);
}
{ // She sets down: her weight on the stone, her wings folding, and a low voice let out with it.
  let x = new Float32Array(N(1.9));
  thump(x, 0, 100, 38, .05, .18, 1.5);
  air(x, 0, .3, 71, "lp", () => 950, .7, t => env(t, .003, .06), .9);
  air(x, .05, .7, 73, "bp", t => 1300 - 700 * Math.min(1, t / .5), 1.1, t => bell(t, .22, .18), .6);
  air(x, .02, .9, 72, "lp", () => 150, .8, t => env(t, .04, .25), .9);
  choir(x, .08, 1.6, 74, [t => HZ.D4 * Math.pow(2, -Math.min(1, t / 1.2) / 12), t => HZ.A3 * Math.pow(2, -Math.min(1, t / 1.2) * .5 / 12)], t => .35 - .3 * Math.min(1, t / 1.2), t => env(t, .15, 9) * Math.min(1, Math.max(0, (1.5 - t) / 1.1)) ** 1.4, .55, { per: 2, breath: .3, vib: .005 });
  x = hall(x, .4);
  finish("QueenLand", x, .84, 1.3);
}
{ // Her anger: the wings cracked wide again, the court's voices driven up on a chord that will not
  // settle, and her own over them, hard and climbing.
  let x = new Float32Array(N(2.8));
  air(x, 0, .3, 75, "bp", () => 1000, .9, t => env(t, .005, .07), 2.2);
  thump(x, 0, 98, 30, .08, .34, 1.8);
  air(x, 0, 1.4, 76, "bp", t => 300 + 1100 * bell(t, .16, .14), 1.1, t => bell(t, .2, .2) + .3 * env(t - .3, .1, .4), 2.4);
  air(x, 0, 2.4, 77, "lp", () => 150, .8, t => env(t, .05, .7), 1.5);
  const climb = f => t => f * Math.pow(2, Math.min(1, t / 1.1) ** 1.3 / 12);
  choir(x, .03, 2.4, 78, [climb(HZ.D4), climb(HZ.F4), climb(415.3), climb(HZ["C#5"])], t => .85, t => env(t, .05, 9) * Math.min(1, Math.max(0, (2.3 - t) / 1.2)) ** 1.5, 1.0, { per: 3, tilt: 2400, after: .1, vib: .014 });
  voice(x, .1, 1.5, 79, t => HZ.A4 * Math.pow(2, (5 * Math.min(1, t / .5) ** .8) / 12), t => 1, t => env(t, .06, 9) * Math.min(1, Math.max(0, (1.4 - t) / .8)) ** 1.2, .8, { breath: .3, vib: .016, after: .45, tilt: 2700 });
  x = hall(x, .5);
  finish("QueenRage", x, .93, 1.6);
}
{ // She is undone: the blow of it, the pieces coming down, and the court's voices falling away from
  // their chord one by one, closing as they go, until there is only the floor left sounding.
  let x = new Float32Array(N(4.2));
  thump(x, 0, 104, 28, .12, .55, 1.9);
  thump(x, 0, 200, 86, .02, .06, .7);
  air(x, 0, 1.4, 281, "lp", t => 3200 * Math.exp(-t / .28) + 280, .7, t => env(t, .004, .34), 1.7);
  cloud(x, .02, 1.0, 40, 282, 380, 2300, .32, 1.3, .12);
  ring(x, 0, [[61.7, .8, 1.2]], .5, .02);
  const fall = (f, by, late) => t => f * Math.pow(2, -by * Math.min(1, Math.max(0, (t - late) / 2.6)) ** 1.2 / 12);
  choir(x, .01, 3.9, 283, [fall(HZ.D4, 5, .3), fall(HZ.F4, 7, .5), fall(HZ.A4, 9, .2), fall(HZ.D5, 12, .4), fall(HZ.F5, 14, .1)], t => 1 - .9 * Math.min(1, t / 3), t => env(t, .05, 9) * Math.min(1, Math.max(0, (3.8 - t) / 2.8)) ** 1.5, 1.2, { per: 3, tilt: 2200, after: .15, vib: .013 });
  air(x, .05, 3.6, 284, "lp", () => 130, .8, t => env(t, .12, 1.0), 1.4);
  x = hall(x, .55);
  finish("QueenEnd", x, .95, 1.6);
}
// ---- charm
{ // She calls: one voice going up to its note and leaning on it, the court's under hers, the air of
  // the whole place drawn in to her, and a heart beating slowly through it all.
  let x = new Float32Array(N(4.6));
  const line = t => { // A4, up to D5 and held, down through C#5 and Bb4, and up again as it closes
    const semis = t < .5 ? 0 : t < 1.0 ? 5 * ((t - .5) / .5) ** .8 : t < 2.2 ? 5 : t < 2.6 ? 5 - (t - 2.2) / .4 : t < 3.1 ? 4 - 3 * ((t - 2.6) / .5) : t < 3.5 ? 1 : 1 + 4 * Math.min(1, (t - 3.5) / .6);
    return HZ.A4 * Math.pow(2, semis / 12);
  };
  voice(x, .1, 4.3, 301, line, t => .55 + .4 * Math.min(1, t / 1.0) - .25 * bell(t, 3.0, .5), t => Math.min(1, t / .35) * Math.min(1, Math.max(0, (4.25 - t) / .3)) * (.75 + .25 * Math.min(1, t / 3.6)), 1.5, { breath: .22, vib: .013, after: .6, tilt: 2000 });
  choir(x, 0, 4.4, 302, [HZ.D4, HZ.F4, HZ.A4], t => .15 + .35 * Math.min(1, t / 4), t => Math.min(1, t / 1.2) * Math.min(1, Math.max(0, (4.35 - t) / .4)) * (.5 + .5 * (t / 4.4) ** 2), 1.1, { per: 3, vib: .007, breath: .25 });
  air(x, 0, 4.4, 303, "bp", t => 300 + 500 * (t / 4.4) ** 2, 1.1, t => Math.min(1, t / .8) * (.4 + .6 * (t / 4.4) ** 2) * Math.min(1, Math.max(0, (4.4 - t) / .15)), 1.0);
  air(x, 0, 4.4, 304, "lp", () => 140, .8, t => Math.min(1, t / 1) * (.4 + .6 * (t / 4.4) ** 2) * Math.min(1, Math.max(0, (4.4 - t) / .15)), .6);
  [.25, 1.2, 2.1, 2.9, 3.55, 4.05].forEach((t, k) => { thump(x, t, 78, 40, .04, .11, .38 + .05 * k); thump(x, t + .2, 64, 38, .03, .08, .22 + .03 * k); });
  x = hall(x, .5);
  finish("AllureCall", x, .86, 1.3);
}
{ // Her wings close on whatever she drew in.
  let x = new Float32Array(N(2.0));
  air(x, 0, .25, 311, "bp", () => 800, .9, t => env(t, .004, .06), 2.6);
  thump(x, 0, 100, 30, .08, .38, 2.0);
  thump(x, 0, 190, 86, .02, .05, .7);
  air(x, 0, 1.3, 312, "bp", t => 1300 * Math.exp(-t / .25) + 260, 1.2, t => env(t, .01, .3), 2.2);
  air(x, .03, 1.8, 313, "lp", () => 140, .8, t => env(t, .06, .45), 1.4);
  choir(x, .02, 1.7, 314, [HZ.D4, HZ.F4, HZ.A4, HZ.D5], t => .9 - .7 * Math.min(1, t / 1.2), t => env(t, .04, 9) * Math.min(1, Math.max(0, (1.6 - t) / 1.2)) ** 1.6, .7, { per: 3, tilt: 2000, after: .1 });
  x = hall(x, .45);
  finish("AllureClose", x, .93, 1.6);
}
{ // One tug of her pull: the air about the player snatched in towards her, and a heart's beat landing
  // under it. Short and dry, so that one can follow another without running together.
  let x = new Float32Array(N(.62));
  air(x, 0, .2, 341, "bp", t => 320 + 900 * (t / .19) ** 2, 1.4, t => (t / .19) ** 2 * Math.min(1, Math.max(0, (.2 - t) / .012)), 1.5);
  thump(x, .17, 92, 42, .035, .1, 1.6);
  thump(x, .17, 170, 80, .015, .03, .5);
  air(x, .17, .3, 342, "lp", t => 900 * Math.exp(-t / .07) + 160, .8, t => env(t, .004, .08), .9);
  x = hall(x, .25);
  finish("AllureTug", x, .8, 1.4);
}
{ // Her eyes open on the player: two voices a hair apart that will not part, whispering round them,
  // and a heart going faster.
  let x = new Float32Array(N(2.9));
  const grow = t => Math.min(1, t / 2.6) ** 1.6 * Math.min(1, Math.max(0, (2.75 - t) / .12));
  choir(x, 0, 2.8, 321, [HZ.A4, HZ.Bb4, HZ.E5], t => .3 + .7 * Math.min(1, t / 2.6), grow, 2.2, { per: 3, vib: .009, after: .3, tilt: 2100, breath: .25 });
  choir(x, 0, 2.8, 322, [HZ.D4], t => .2, grow, .8, { per: 3, vib: .006 });
  const r = rng(323);
  for (let k = 0; k < 26; k++) { const t0 = .1 + 2.6 * r(), f = 2600 + 2400 * r(); air(x, t0, .16, 330 + k, "bp", () => f, 2.2, t => bell(t, .07, .045), .25 + .5 * (t0 / 2.7)); }
  air(x, 0, 2.75, 324, "lp", () => 150, .8, t => grow(t), .45);
  for (let t0 = .15, gap = .52; t0 < 2.7; t0 += gap, gap = Math.max(.2, gap * .84)) { const g = .5 + .5 * (t0 / 2.7); thump(x, t0, 80, 42, .04, .1, .5 * g); thump(x, t0 + Math.min(.16, gap * .4), 66, 40, .03, .07, .28 * g); }
  x = hall(x, .4);
  finish("GazeOpen", x, .84, 1.3);
}
{ // Caught: the heart misses, and her voice comes down over it sweet and slow.
  let x = new Float32Array(N(2.4));
  thump(x, 0, 96, 34, .07, .3, 1.7);
  thump(x, .26, 74, 36, .05, .2, 1.1);
  air(x, 0, .8, 341, "lp", t => 1800 * Math.exp(-t / .2) + 240, .7, t => env(t, .005, .22), 1.1);
  voice(x, .05, 2.1, 342, t => HZ.F5 * Math.pow(2, (-8 * Math.min(1, t / 1.5) ** 1.2) / 12), t => .95 - .5 * Math.min(1, t / 1.6), t => env(t, .08, 9) * Math.min(1, Math.max(0, (2.0 - t) / 1.4)) ** 1.3, .9, { breath: .35, vib: .012, after: .5, tilt: 2000 });
  choir(x, .03, 2.1, 343, [HZ.Bb3, HZ.D4, HZ.F4], t => .4, t => env(t, .1, 9) * Math.min(1, Math.max(0, (2.0 - t) / 1.5)) ** 1.4, .7, { per: 3, vib: .008, breath: .25 });
  x = hall(x, .5);
  finish("GazeCaught", x, .88, 1.4);
}
{ // Not met: the look breaks like something thin underfoot, and she lets her breath go.
  let x = new Float32Array(N(1.5));
  thump(x, 0, 120, 52, .04, .12, 1.0);
  air(x, 0, .2, 351, "bp", () => 1500, .9, t => env(t, .003, .03), 1.2);
  cloud(x, .01, .45, 16, 352, 500, 2200, .3, 1.3, .12);
  voice(x, .06, 1.1, 353, t => HZ.E4 * Math.pow(2, (-3 * Math.min(1, t / .8)) / 12), t => .7 - .5 * Math.min(1, t / .9), t => env(t, .05, 9) * Math.min(1, Math.max(0, (1.05 - t) / .8)) ** 1.3, .5, { breath: .7, vib: .004, tilt: 1700 });
  air(x, .05, 1.0, 354, "bp", t => 900 - 400 * Math.min(1, t / .7), 1.0, t => bell(t, .2, .22), .5);
  x = hall(x, .35);
  finish("GazeMissed", x, .76, 1.3);
}
{ // A spell called: something dark drawn in to her hand and let go.
  const x = new Float32Array(N(1.0));
  air(x, 0, .5, 81, "bp", t => 500 + 1300 * (t / .45) ** 2, 2.4, t => Math.min(1, t / .45) ** 2 * (t < .46 ? 1 : 0), 1.3);
  ring(x, 0, [[311, .6, 9], [466, .4, 9]], 0);
  for (let i = 0; i < N(.46); i++) { const t = i / SR, g = (t / .46) ** 2 * .22; x[i] += (Math.sin(2 * Math.PI * 311 * t) + .7 * Math.sin(2 * Math.PI * 466 * t)) * g; }
  thump(x, .46, 96, 42, .05, .16, 1.3);
  air(x, .46, .5, 82, "lp", t => 1800 * Math.exp(-t / .12) + 200, .7, t => env(t, .004, .14), 1.0);
  ring(x, .46, GLASS(311), .22);
  finish("QueenCast", x, .82);
}
{ // A sign drawn across the floor.
  const x = new Float32Array(N(.55));
  air(x, 0, .45, 91, "bp", t => 2800 - 2000 * Math.min(1, t / .32), 2.2, t => bell(t, .14, .12), 1.0);
  thump(x, .3, 84, 50, .03, .07, .5);
  ring(x, .3, [[262, 1, .16], [392, .5, .12]], .2);
  finish("LaneMark", x, .62);
}
{ // Thorns break up through the paving in a wave.
  const x = new Float32Array(N(1.25));
  thump(x, 0, 90, 42, .05, .13, 1.0);
  air(x, 0, 1.1, 101, "lp", () => 160, .8, t => bell(t, .35, .35), 1.6);
  const r = rng(102);
  for (let k = 0; k < 22; k++) {
    const t0 = .02 + .62 * k / 22 + .02 * r(), g = .5 + .5 * Math.sin(Math.PI * k / 22);
    air(x, t0, .2, 110 + k, "bp", () => 500 + 1400 * r(), 1, t => env(t, .002, .03 + .03 * r()), 1.2 * g);
    thump(x, t0, 170, 80, .02, .035, .3 * g);
  }
  finish("ThornRise", x, .86, 1.5);
}
{ // A line of the star takes fire end to end.
  const x = new Float32Array(N(1.7));
  air(x, 0, .9, 121, "lp", () => 300, .8, t => env(t, .05, .3), 2.0);
  air(x, 0, 1.6, 122, "bp", t => 500 + 700 * bell(t, .25, .25), .9, t => env(t, .08, .5), 1.2);
  const r = rng(123);
  for (let k = 0; k < 34; k++) { const t0 = .05 + 1.4 * r(); air(x, t0, .06, 130 + k, "bp", () => 1800 + 2600 * r(), 1.5, t => env(t, .001, .012), .5 * Math.exp(-t0 / .8)); }
  thump(x, .02, 80, 40, .06, .18, .9);
  finish("FireWall", x, .84);
}
{ // Rings are stamped on the floor and something heavy is loosed far overhead: a knock in the stone, the
  // air drawn down after it, crystal cracking as it comes, and a low dark note with no struck edge.
  const x = new Float32Array(N(1.15));
  thump(x, 0, 92, 42, .05, .18, 1.2);
  thump(x, 0, 180, 90, .02, .05, .4);
  air(x, 0, .9, 141, "bp", t => 1900 - 1500 * Math.min(1, t / .7), 1.5, t => bell(t, .3, .26), 1.1);
  air(x, 0, 1.0, 142, "lp", () => 150, .8, t => env(t, .1, .3), 1.3);
  cloud(x, .06, .6, 14, 143, 500, 2200, .26, 1.3, .25);
  ring(x, .02, [[185, 1, .3], [370, .3, .2]], .2, .04);
  finish("FangMark", x, .74, 1.4);
}
{ // A fang of crystal drives into the floor: the weight of it first and longest, stone breaking under
  // it, the crystal itself ringing low, and the paving it threw up coming down.
  const x = new Float32Array(N(1.45));
  thump(x, 0, 130, 30, .07, .34, 1.9);
  thump(x, 0, 220, 90, .02, .06, .8);
  air(x, 0, .3, 151, "lp", () => 2800, .7, t => env(t, .002, .05), 2.2);
  air(x, 0, .6, 154, "bp", t => 380 + 500 * Math.exp(-t / .08), .8, t => env(t, .004, .14), 4.2);
  ring(x, 0, GLASS(370).map(p => [p[0], p[1], p[2] * .4]), .2);          // the crystal cracks; it does not ring on
  cloud(x, .03, .65, 26, 155, 300, 1700, .8, 1.3, .12);
  cloud(x, .02, .45, 14, 152, 1500, 5200, .32);
  air(x, .03, 1.3, 153, "lp", () => 140, .8, t => env(t, .06, .34), 1.4);
  finish("FangHit", x, .93, 1.7);
}
{ // Her wings go wide and high: the air they gather, then the leather of them cracking taut with all
  // her weight behind it.
  const x = new Float32Array(N(1.55));
  air(x, 0, .9, 161, "bp", t => 300 + 800 * Math.min(1, t / .5), 1.1, t => bell(t, .4, .22), 3.6);
  air(x, 0, .9, 162, "lp", () => 200, .8, t => bell(t, .4, .24), 1.5);
  air(x, .44, .3, 163, "bp", () => 850, .8, t => env(t, .004, .07), 3.2);
  air(x, .44, .5, 165, "bp", t => 500 + 900 * Math.exp(-t / .1), .9, t => env(t, .01, .14), 1.8);
  thump(x, .44, 92, 34, .06, .26, 1.7);
  thump(x, .44, 170, 85, .02, .05, .5);
  air(x, .45, .85, 164, "lp", () => 170, .8, t => env(t, .04, .3), 1.3);
  finish("WingSpread", x, .86, 1.5);
}
{ // An edge of wind thrown off a wing: a great low blow as it leaves her, the roar of it going out, and
  // the floor torn under it all the way down the hall.
  const x = new Float32Array(N(1.7));
  thump(x, 0, 88, 30, .08, .36, 1.9);
  thump(x, 0, 170, 80, .025, .06, .6);
  air(x, 0, 1.3, 171, "bp", t => 1500 * Math.exp(-t / .32) + 340, 1.2, t => env(t, .02, .38), 5.2);
  air(x, 0, .5, 175, "bp", t => 2600 * Math.exp(-t / .12) + 900, 1.4, t => env(t, .008, .1), 1.6);
  air(x, 0, 1.3, 172, "lp", () => 260, .8, t => env(t, .03, .4), 1.4);
  air(x, .05, 1.6, 173, "lp", () => 130, .8, t => env(t, .15, .42), 1.1);
  cloud(x, .1, 1.0, 18, 174, 350, 1700, .5, 1.1, .1);
  finish("WingEdge", x, .92, 1.6);
}
{ // She takes to the air: one great downbeat and a lighter one after it.
  const x = new Float32Array(N(.95));
  [[.0, 1], [.5, .6]].forEach(([t0, g], k) => {
    air(x, t0, .45, 181 + k, "lp", () => 260, .8, t => bell(t, .14, .09), 2.2 * g);
    air(x, t0, .45, 185 + k, "bp", t => 420 + 500 * bell(t, .14, .1), 1.1, t => bell(t, .17, .1), 1.2 * g);
    thump(x, t0 + .1, 78, 42, .04, .1, .8 * g);
  });
  finish("WingBeat", x, .82);
}
{ // The ring under her stops following: two knocks of iron on stone.
  const x = new Float32Array(N(.5));
  [0, .13].forEach((t0, k) => { thump(x, t0, 150, 70, .025, .06, .9); ring(x, t0, IRON(k == 0 ? 330 : 440), .5, .003); });
  finish("DiveLock", x, .66);
}
{ // She comes down.
  const x = new Float32Array(N(1.7));
  thump(x, 0, 105, 28, .1, .45, 1.8);
  air(x, 0, .5, 191, "lp", () => 2300, .7, t => env(t, .002, .08), 1.5);
  cloud(x, .03, .7, 34, 192, 300, 1900, .4, 1.3, .12);
  air(x, .02, 1.6, 193, "lp", () => 140, .8, t => env(t, .06, .5), 1.4);
  finish("DiveSlam", x, .93, 1.7);
}
// ---- the end of all charm
{ // It begins: a great bell struck far down, and a low horn held under it. The horn is one harmonic
  // series, so nothing in it beats or wavers.
  const x = new Float32Array(N(2.4));
  ring(x, 0, DEEP(110), .5, .006);
  thump(x, 0, 90, 40, .06, .2, .9);
  for (let i = 0; i < x.length; i++) {
    const t = i / SR, g = Math.min(1, t / .5) * Math.min(1, (2.4 - t) / .7) * .2;
    let v = 0; for (let h = 1; h <= 9; h++) v += Math.sin(2 * Math.PI * 55 * h * t) / Math.pow(h, 1.15);
    x[i] += v * g;
  }
  air(x, 0, 2.3, 201, "bp", t => 500 + 500 * t, 1.2, t => Math.min(1, t / 1.2) * Math.min(1, (2.3 - t) / .5), .3);
  finish("DoomCall", x, .84);
}
{ // A toll for each line of the star.
  const x = new Float32Array(N(1.8));
  ring(x, 0, DEEP(147), .7, .005);
  thump(x, 0, 120, 60, .03, .08, 1.0);
  air(x, 0, .1, 211, "bp", () => 1900, .9, t => env(t, .002, .02), .4);
  finish("DoomToll", x, .86);
}
{ // The star closes: air and crystal rising to the moment it goes off.
  const x = new Float32Array(N(1.0));
  air(x, 0, .98, 221, "bp", t => 300 * Math.pow(12, t / .95), 1.7, t => (t / .95) ** 2.2, 2.0);
  air(x, 0, .98, 222, "lp", () => 180, .8, t => (t / .95) ** 2, 1.5);
  for (let i = 0; i < x.length; i++) { const t = i / SR, g = (t / .95) ** 3 * .16; x[i] += (Math.sin(2 * Math.PI * 1175 * t) + .7 * Math.sin(2 * Math.PI * 1568 * t) + .5 * Math.sin(2 * Math.PI * 2093 * t)) * g; }
  finish("DoomRise", x, .82);
}
{ // It goes off.
  const x = new Float32Array(N(2.7));
  thump(x, 0, 100, 26, .14, .6, 2.0);
  air(x, 0, 1.6, 231, "lp", t => 3800 * Math.exp(-t / .3) + 260, .7, t => env(t, .004, .4), 1.8);
  ring(x, 0, DEEP(98), .45, .004);
  cloud(x, .02, 1.0, 60, 232, 1200, 6000, .22);
  cloud(x, .05, 1.2, 30, 233, 250, 1500, .3, 1.2, .1);
  air(x, .05, 2.6, 234, "lp", () => 130, .8, t => env(t, .12, .85), 1.6);
  finish("DoomBurst", x, .95, 1.8);
}
{ // The warded point shows itself: a clear, open chord and a breath of light.
  const x = new Float32Array(N(1.2));
  [[523, 0], [784, .04], [1047, .08], [1568, .12]].forEach(([f, t0], k) => ring(x, t0, [[f, 1, .55], [f * 2, .3, .3], [f * 3, .12, .2]], .5 - .08 * k, .03));
  air(x, 0, 1.0, 241, "bp", () => 5200, 1.2, t => env(t, .08, .3), .12);
  thump(x, 0, 130, 80, .03, .1, .3);
  finish("WardRise", x, .7, 1.1);
}
{ // She breaks: cracks running through her faster and faster, and the ground growling under it.
  const x = new Float32Array(N(2.1));
  thump(x, 0, 100, 40, .06, .2, 1.2);
  air(x, 0, .5, 251, "lp", t => 2400 * Math.exp(-t / .15) + 300, .7, t => env(t, .004, .14), 1.0);
  air(x, 0, 2.0, 252, "lp", () => 150, .8, t => .3 + (t / 2) ** 2 * 1.4, 1.2);
  const r = rng(253);
  for (let t0 = .28, gap = .25; t0 < 1.98; t0 += gap, gap = Math.max(.05, gap * .86)) {
    const f = 900 + 3200 * r(), g = .35 + .5 * (t0 / 2);
    air(x, t0, .14, Math.floor(260 + t0 * 100), "bp", () => f, 1.2, t => env(t, .002, .028), 1.4 * g);
    ring(x, t0, GLASS(f * .9).map(p => [p[0], p[1], p[2] * .3]), .22 * g, .003);
    thump(x, t0, 140, 70, .02, .04, .3 * g);
  }
  finish("QueenFall", x, .88, 1.5);
}
