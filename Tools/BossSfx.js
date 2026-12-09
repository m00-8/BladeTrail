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

// ---- the seal
{ // A point of the star catches: fire taking in two bowls, a stone note under it, a glass note over it.
  const x = new Float32Array(N(1.0));
  thump(x, 0, 95, 46, .04, .11, 1.1);
  air(x, 0, .7, 11, "lp", t => 900 - 600 * Math.min(1, t / .5), .8, t => env(t, .025, .2), 1.4);
  air(x, .02, .8, 12, "bp", t => 2400, 1.1, t => env(t, .03, .22) * (.6 + .4 * Math.sin(t * 90) ** 2), .25);
  ring(x, .01, GLASS(392), .34);
  finish("SealLit", x, .86);
}
{ // The star goes out: a breath of ash and a dull knock.
  const x = new Float32Array(N(.9));
  air(x, 0, .8, 21, "bp", t => 2600 - 2000 * Math.min(1, t / .6), 1.3, t => env(t, .03, .22), 1.0);
  thump(x, .03, 80, 44, .05, .12, .8);
  ring(x, .03, [[196, 1, .3], [233, .5, .22]], .22);
  finish("SealBreak", x, .7);
}
{ // A chain parts: the clank of the link, the stone under it, and the loose end rattling down.
  const x = new Float32Array(N(.75));
  thump(x, 0, 120, 58, .03, .07, 1.0);
  ring(x, 0, IRON(430), .8, .002);
  air(x, 0, .1, 31, "bp", () => 2600, .9, t => env(t, .002, .02), .7);
  [.09, .16, .22, .3, .41].forEach((t, k) => { ring(x, t, IRON(520 + 90 * k), .34 - .05 * k, .002); thump(x, t, 150, 90, .02, .03, .18); });
  finish("ChainSnap", x, .8);
}
{ // The seal gives way: the ground growling up, air drawn in, and a heart beating faster and faster.
  const x = new Float32Array(N(2.15));
  air(x, 0, 2.1, 41, "lp", () => 130, .9, t => (t / 2) ** 2 * 2.4, 1.6);
  air(x, 0, 2.1, 42, "bp", t => 220 + 1500 * (t / 2) ** 2, 1.6, t => (t / 2) ** 1.6, 1.0);
  [0, .46, .86, 1.18, 1.43, 1.62, 1.76, 1.87, 1.95].forEach((t, k) => { thump(x, t, 86, 48, .035, .09, .55 + .09 * k); thump(x, t + .11, 70, 44, .03, .07, .3 + .05 * k); });
  finish("SummonBuild", x, .82);
}
{ // The heart bursts: a great low blow, the air of it, and crystal going everywhere.
  const x = new Float32Array(N(1.9));
  thump(x, 0, 110, 32, .09, .36, 1.6);
  air(x, 0, 1.1, 51, "lp", t => 3200 * Math.exp(-t / .25) + 300, .7, t => env(t, .004, .26), 1.5);
  cloud(x, .01, .75, 70, 52, 1400, 6500, .3);
  ring(x, 0, GLASS(523), .3); ring(x, .02, GLASS(659), .2);
  air(x, .05, 1.8, 53, "lp", () => 170, .8, t => env(t, .1, .6), 1.1);
  finish("HeartBurst", x, .92, 1.6);
}
{ // Her wings thrown open: leather cracking taut, a wall of air behind it.
  const x = new Float32Array(N(1.4));
  air(x, 0, .3, 61, "bp", () => 1000, .9, t => env(t, .005, .06), 1.5);
  thump(x, 0, 92, 38, .06, .22, 1.3);
  air(x, 0, 1.3, 62, "bp", t => 260 + 900 * bell(t, .16, .14), 1.1, t => bell(t, .2, .2) + .3 * env(t - .3, .1, .4), 1.7);
  air(x, 0, 1.3, 63, "lp", () => 220, .8, t => env(t, .03, .4), 1.2);
  finish("WingBurst", x, .9, 1.5);
}
{ // She sets down.
  const x = new Float32Array(N(.8));
  thump(x, 0, 100, 40, .045, .14, 1.4);
  air(x, 0, .3, 71, "lp", () => 950, .7, t => env(t, .003, .06), .8);
  air(x, .02, .7, 72, "lp", () => 150, .8, t => env(t, .04, .22), .8);
  finish("QueenLand", x, .82);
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
{ // Rings appear on the floor: crystal answering from overhead, falling in pitch.
  const x = new Float32Array(N(.75));
  [1568, 1397, 1175, 1047, 880].forEach((f, k) => ring(x, k * .065, GLASS(f).map(p => [p[0], p[1], p[2] * .45]), .5 - .05 * k, .006));
  air(x, 0, .6, 141, "bp", t => 3000 - 1500 * t, 1.5, t => bell(t, .2, .2), .18);
  thump(x, 0, 110, 60, .03, .08, .35);
  finish("FangMark", x, .6);
}
{ // A fang of crystal drives into the floor.
  const x = new Float32Array(N(1.0));
  thump(x, 0, 120, 38, .05, .2, 1.5);
  air(x, 0, .3, 151, "lp", () => 2800, .7, t => env(t, .002, .05), 1.1);
  ring(x, 0, GLASS(740), .3); ring(x, .01, GLASS(1109), .18);
  cloud(x, .02, .4, 22, 152, 1500, 5200, .22);
  air(x, .03, .8, 153, "lp", () => 160, .8, t => env(t, .05, .25), .7);
  finish("FangHit", x, .88, 1.5);
}
{ // Her wings go wide and high.
  const x = new Float32Array(N(.9));
  air(x, 0, .8, 161, "bp", t => 300 + 900 * Math.min(1, t / .5), 1.3, t => bell(t, .42, .2), 1.5);
  air(x, 0, .8, 162, "lp", () => 240, .8, t => bell(t, .4, .22), 1.3);
  air(x, .44, .2, 163, "bp", () => 1100, .9, t => env(t, .004, .045), .9);
  thump(x, .44, 84, 44, .04, .1, .7);
  finish("WingSpread", x, .76);
}
{ // An edge of wind thrown off a wing.
  const x = new Float32Array(N(.8));
  thump(x, 0, 96, 44, .04, .1, 1.1);
  air(x, 0, .6, 171, "bp", t => 2400 * Math.exp(-t / .16) + 420, 2.2, t => env(t, .012, .17), 2.0);
  air(x, 0, .7, 172, "lp", () => 300, .8, t => env(t, .02, .2), 1.0);
  ring(x, .01, [[2960, 1, .1], [4180, .6, .07]], .07, .004);
  finish("WingEdge", x, .84);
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
