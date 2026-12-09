// The guardian hall's music, procedural: a dark D minor war drum loop that repeats without a seam.
// Usage: node Tools/HallMusic.js Assets/Archer/Resources/TrailSounds
// 100 BPM, 16 bars: bars 1-4 drums, drone and the low riff; 5-8 the horns come in; 9-16 everything,
// with a slow horn line over it. The tail of the last bar is folded back onto the first.
const fs = require("fs"), path = require("path");
const SR = 32000, BPM = 100, BEAT = 60 / BPM, BAR = BEAT * 4, BARS = 16, LEN = BAR * BARS, TAIL = 3.5;
const out = process.argv[2];
if (!out) throw new Error("output folder?");
const N = Math.floor((LEN + TAIL) * SR), mix = new Float32Array(N);
function rng(seed) { let s = seed >>> 0 || 1; return () => { s ^= s << 13; s >>>= 0; s ^= s >>> 17; s ^= s << 5; s >>>= 0; return s / 4294967296; }; }
const r = rng(5);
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
const hz = m => 440 * Math.pow(2, (m - 69) / 12);
const NOTE = { C: 0, "C#": 1, D: 2, Eb: 3, E: 4, F: 5, "F#": 6, G: 7, A: 9, Bb: 10, B: 11 };
const midi = s => { const m = /^([A-G](?:#|b)?)(-?\d)$/.exec(s); return NOTE[m[1]] + 12 * (+m[2] + 1); };
// A band-limited saw (polyBLEP).
function blep(t, dt) { if (t < dt) { t /= dt; return t + t - t * t - 1; } if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; } return 0; }
function saw(phase, dt) { return 2 * phase - 1 - blep(phase, dt); }
function add(at, buf, gain) { const o = Math.floor(at * SR); for (let i = 0; i < buf.length && o + i < N; i++) if (o + i >= 0) mix[o + i] += buf[i] * gain; }

// A taiko-like drum: a pitched body dropping, the skin's slap and a little of the room.
function drum(f0, f1, decay, slap) {
  const n = Math.floor((decay * 5 + .05) * SR), b = new Float32Array(n), lp = new Biquad("lp", 1300, .7);
  let ph = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR, f = f1 + (f0 - f1) * Math.exp(-t / .045); ph += 2 * Math.PI * f / SR;
    b[i] = Math.sin(ph) * Math.exp(-t / decay) * (t < .002 ? t / .002 : 1) + lp.run(r() * 2 - 1) * Math.exp(-t / .03) * slap;
    b[i] = Math.tanh(b[i] * 1.6);
  }
  return b;
}
// The sticks knocked together / a rim: short and bright.
function clack() {
  const n = Math.floor(.09 * SR), b = new Float32Array(n), bp = new Biquad("bp", 2300, 2.5);
  for (let i = 0; i < n; i++) { const t = i / SR; b[i] = bp.run(r() * 2 - 1) * Math.exp(-t / .018) * 3 + Math.sin(2 * Math.PI * 880 * t) * Math.exp(-t / .012) * .3; }
  return b;
}
// The low riff: a saw plucked through a closing filter, with a second saw a hair off for weight.
function pluck(m, len, bright) {
  const n = Math.floor((len + .25) * SR), b = new Float32Array(n), lp = new Biquad("lp", 1500, 1.4), f = hz(m);
  let p1 = 0, p2 = 0;
  for (let i = 0; i < n; i++) {
    const t = i / SR, dt1 = f / SR, dt2 = f * 1.004 / SR;
    p1 = (p1 + dt1) % 1; p2 = (p2 + dt2) % 1;
    lp.set(220 + bright * Math.exp(-t / .07), 1.4);
    const amp = (t < .004 ? t / .004 : 1) * Math.exp(-t / (len * .9)) * (t > len ? Math.exp(-(t - len) / .04) : 1);
    b[i] = lp.run(saw(p1, dt1) + saw(p2, dt2) * .7) * amp;
  }
  return b;
}
// Horns: a stack of saws, slow to speak, a filter opening as they swell, a slow vibrato.
function horn(notes, len, cutoff, vib) {
  const n = Math.floor((len + 1.2) * SR), b = new Float32Array(n), lp = new Biquad("lp", cutoff, .9);
  const ph = notes.map(() => [0, 0]);
  for (let i = 0; i < n; i++) {
    const t = i / SR, att = Math.min(1, t / .45), rel = t > len ? Math.exp(-(t - len) / .35) : 1;
    lp.set(cutoff * (.45 + .55 * att) * (t > len ? .7 : 1), .9);
    let v = 0;
    notes.forEach((m, k) => { const f = hz(m) * (1 + vib * Math.sin(2 * Math.PI * 5.1 * t + k)); for (let d = 0; d < 2; d++) { const fd = f * (d ? 1.006 : .997), dt = fd / SR; ph[k][d] = (ph[k][d] + dt) % 1; v += saw(ph[k][d], dt); } });
    b[i] = lp.run(v / notes.length) * att * att * rel;
  }
  return b;
}
// A great low boom at the head of each phrase.
function boom() {
  const n = Math.floor(3 * SR), b = new Float32Array(n), lp = new Biquad("lp", 400, .7); let ph = 0, br = 0;
  for (let i = 0; i < n; i++) { const t = i / SR, f = 31 + 28 * Math.exp(-t / .3); ph += 2 * Math.PI * f / SR; br = (br + .02 * (r() * 2 - 1)) / 1.02; b[i] = Math.tanh((Math.sin(ph) * Math.exp(-t / .9) + lp.run(br * 4) * Math.exp(-t / .5)) * 1.4); }
  return b;
}

const BIG = drum(72, 44, .32, .55), MID = drum(118, 82, .18, .45), CLACK = clack(), BOOM = boom();
// Bars: i, i, VI, V over and over (Dm Dm Bb A).
const CHORDS = [["D3", "F3", "A3"], ["D3", "F3", "A3"], ["Bb2", "D3", "F3"], ["A2", "C#3", "E3"]];
const RIFF = [
  ["D2", "D2", "A2", "D2", "F2", "D2", "E2", "D2"],
  ["D2", "D2", "A2", "D2", "F2", "E2", "D2", "C2"],
  ["Bb1", "Bb1", "F2", "Bb1", "D2", "Bb1", "C2", "Bb1"],
  ["A1", "A1", "E2", "A1", "C#2", "A1", "E2", "G2"]];
// The slow line over bars 9-16: [note, start beat in the bar, beats].
const LINE = [
  [["A3", 0, 2], ["D4", 2, 2]], [["C4", 0, 1.5], ["A3", 1.5, .5], ["F3", 2, 2]], [["Bb3", 0, 3], ["A3", 3, 1]], [["G3", 0, 2], ["E3", 2, 2]],
  [["A3", 0, 2], ["D4", 2, 2]], [["F4", 0, 1.5], ["E4", 1.5, .5], ["D4", 2, 2]], [["D4", 0, 2], ["C4", 2, 1], ["Bb3", 3, 1]], [["A3", 0, 4]]];

for (let bar = 0; bar < BARS; bar++) {
  const t0 = bar * BAR, q = bar % 4, full = bar >= 8, horns = bar >= 4;
  if (q === 0) add(t0, BOOM, bar === 0 || bar === 8 ? .9 : .6);
  // Drums: the big drum on 1 and 3 and pushing into the next bar, the mid drum answering.
  add(t0, BIG, 1); add(t0 + 2 * BEAT, BIG, .85);
  add(t0 + 1.5 * BEAT, MID, .55); add(t0 + 3 * BEAT, MID, .6); add(t0 + 3.5 * BEAT, MID, .5);
  if (full) { add(t0 + .75 * BEAT, MID, .35); add(t0 + 2.75 * BEAT, MID, .35); }
  add(t0 + BEAT, CLACK, .32); add(t0 + 3 * BEAT, CLACK, .32);
  // Every fourth bar ends in a roll into the next phrase.
  if (q === 3) for (let k = 0; k < 4; k++) add(t0 + (3 + k * .25) * BEAT, k % 2 ? MID : BIG, .45 + .12 * k);
  // The riff in eighths, the first of each beat leaning harder.
  RIFF[q].forEach((n, k) => add(t0 + k * BEAT / 2, pluck(midi(n), BEAT / 2 * .8, horns ? 1700 : 1200), (k % 2 ? .3 : .42) * (full ? 1.1 : 1)));
  // The drone under it all, swelling into each phrase.
  if (horns) add(t0, horn(CHORDS[q].map(midi), BAR - .08, full ? 1500 : 1000, .0025), full ? .34 : .26);
  if (full) for (const [n, at, beats] of LINE[bar - 8]) add(t0 + at * BEAT, horn([midi(n), midi(n) - 12], beats * BEAT - .06, 2100, .004), .3);
}
// The drone: D an octave and a fifth under, never stopping.
{
  const lp = new Biquad("lp", 260, .8); let a = 0, b = 0, c = 0;
  for (let i = 0; i < N; i++) {
    const t = i / SR, f = hz(midi("D1")), phrase = (t % (BAR * 4)) / (BAR * 4);
    a = (a + f / SR) % 1; b = (b + f * 2.003 / SR) % 1; c = (c + f * 1.5 / SR) % 1;
    lp.set(200 + 160 * phrase, .8);
    mix[i] += lp.run(saw(a, f / SR) + saw(b, 2 * f / SR) * .6 + saw(c, 1.5 * f / SR) * .35) * .16 * (.7 + .3 * phrase);
  }
}
// A hall round it.
function reverb(x, wet, room, damp) {
  const scale = SR / 44100, combs = [1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617].map(d => ({ buf: new Float32Array(Math.floor(d * scale)), i: 0, f: 0 }));
  const alls = [556, 441, 341, 225].map(d => ({ buf: new Float32Array(Math.floor(d * scale)), i: 0 })), y = new Float32Array(x.length);
  for (let n = 0; n < x.length; n++) {
    const inp = x[n] * .015; let s = 0;
    for (const c of combs) { const o = c.buf[c.i]; c.f = o * (1 - damp) + c.f * damp; c.buf[c.i] = inp + c.f * room; c.i = (c.i + 1) % c.buf.length; s += o; }
    for (const a of alls) { const o = a.buf[a.i]; a.buf[a.i] = s + o * .5; s = o - s; a.i = (a.i + 1) % a.buf.length; }
    y[n] = x[n] + s * wet;
  }
  return y;
}
let song = reverb(mix, .55, .86, .35);
// Fold the tail back over the start so the loop runs on without a seam.
const L = Math.floor(LEN * SR), loop = new Float32Array(L);
for (let i = 0; i < L; i++) loop[i] = song[i] + (i < N - L ? song[L + i] : 0);
const hp = new Biquad("hp", 28, .7);
// Run the high-pass through twice so it has settled when the loop is taken.
for (let pass = 0; pass < 2; pass++) for (let i = 0; i < L; i++) { const v = hp.run(loop[i]); if (pass) loop[i] = v; }
let peak = 0; for (const v of loop) peak = Math.max(peak, Math.abs(v));
const g = .85 / peak, data = Buffer.alloc(L * 2); let rms = 0;
for (let i = 0; i < L; i++) { const v = Math.tanh(loop[i] * g * 1.1) / Math.tanh(1.1); rms += v * v; data.writeInt16LE(Math.round(Math.max(-1, Math.min(1, v)) * 32767), i * 2); }
const h = Buffer.alloc(44);
h.write("RIFF", 0); h.writeUInt32LE(36 + data.length, 4); h.write("WAVE", 8); h.write("fmt ", 12); h.writeUInt32LE(16, 16);
h.writeUInt16LE(1, 20); h.writeUInt16LE(1, 22); h.writeUInt32LE(SR, 24); h.writeUInt32LE(SR * 2, 28); h.writeUInt16LE(2, 32); h.writeUInt16LE(16, 34);
h.write("data", 36); h.writeUInt32LE(data.length, 40);
fs.writeFileSync(path.join(out, "Hall.wav"), Buffer.concat([h, data]));
console.log("Hall", LEN.toFixed(1) + "s", "rms", Math.round(Math.sqrt(rms / L) * 32767));
