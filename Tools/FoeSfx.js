// Procedural foe sound effects for BladeTrail. Usage: node Tools/FoeSfx.js Assets/Foes/Resources/TrailSounds
//   Swat  - the succubus swinging the back of her hand: wing and cloth through the air.
//   Shove - the blow landing on the player: a thick, low body hit with no ring to it.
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
function finish(name, x, peak = .89) {
  const hp = new Biquad("hp", 24, .7); let m = 0;
  for (let i = 0; i < x.length; i++) x[i] = hp.run(x[i]);
  const fade = N(.004), tail = N(.03);
  for (let i = 0; i < fade; i++) x[i] *= i / fade;
  for (let i = 0; i < tail; i++) x[x.length - 1 - i] *= i / tail;
  for (const v of x) m = Math.max(m, Math.abs(v));
  const g = peak / (m || 1), data = Buffer.alloc(x.length * 2);
  for (let i = 0; i < x.length; i++) data.writeInt16LE(Math.round(Math.max(-1, Math.min(1, x[i] * g)) * 32767), i * 2);
  const h = Buffer.alloc(44);
  h.write("RIFF", 0); h.writeUInt32LE(36 + data.length, 4); h.write("WAVE", 8); h.write("fmt ", 12); h.writeUInt32LE(16, 16);
  h.writeUInt16LE(1, 20); h.writeUInt16LE(1, 22); h.writeUInt32LE(SR, 24); h.writeUInt32LE(SR * 2, 28); h.writeUInt16LE(2, 32); h.writeUInt16LE(16, 34);
  h.write("data", 36); h.writeUInt32LE(data.length, 40);
  fs.writeFileSync(path.join(out, name + ".wav"), Buffer.concat([h, data]));
  console.log(name, (x.length / SR).toFixed(2) + "s");
}

// The swing. Air pushed aside by an arm and a wing: noise through a band that rises as the hand comes
// round and falls away after it, a lower body of air under it, and the leather of the wing snapping
// open as the blow lands (.3 s in).
{
  const n = N(.62), x = new Float32Array(n), r = rng(71), r2 = rng(913);
  const air = new Biquad("bp", 500, 1.6), low = new Biquad("lp", 320, .8), snapBand = new Biquad("bp", 1500, .9), snapLow = new Biquad("lp", 2600, .7);
  for (let i = 0; i < n; i++)
  {
    const t = i / SR, w = r() * 2 - 1;
    const rise = bell(t, .27, .085);
    air.set(380 + 1500 * rise, 1.4 + 1.2 * rise);
    const whoosh = air.run(w) * (bell(t, .26, .1) * 1.0 + bell(t, .1, .09) * .25);
    const body = low.run(r2() * 2 - 1) * bell(t, .25, .12) * 1.5;
    const snap = snapLow.run(snapBand.run(w)) * env(t - .295, .004, .05) * 1.3;
    x[i] = sat(whoosh * 2.2 + body + snap, 1.4);
  }
  finish("Swat", x, .8);
}

// The hit. A dull, heavy thump: a low tone that drops fast and is gone inside a fifth of a second
// (so it never sings), the slap of the blow over it as a short burst kept under 1.4 kHz, and the
// breath it knocks out as a soft low rush behind.
{
  const n = N(.5), x = new Float32Array(n), r = rng(404);
  const slap = new Biquad("lp", 1400, .7), slapHp = new Biquad("hp", 160, .7), rush = new Biquad("lp", 420, .7);
  let ph = 0, ph2 = 0;
  for (let i = 0; i < n; i++)
  {
    const t = i / SR, w = r() * 2 - 1;
    const f = 52 + 88 * Math.exp(-t / .03); ph += 2 * Math.PI * f / SR; ph2 += 2 * Math.PI * f * 1.5 / SR;
    const thump = (Math.sin(ph) + .35 * Math.sin(ph2)) * env(t, .003, .075);
    const hit = slapHp.run(slap.run(w)) * env(t, .002, .028) * 1.5;
    const breath = rush.run(w) * env(t - .02, .03, .11) * .5;
    x[i] = sat(thump * 1.5 + hit + breath, 1.7);
  }
  finish("Shove", x, .9);
}
