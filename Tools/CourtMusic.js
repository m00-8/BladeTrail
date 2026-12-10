// The succubus queen's court music, procedural: a slow dark sway in D minor that repeats without a seam.
// Usage: node Tools/CourtMusic.js Assets/Foes/Resources/TrailSounds
// Nothing in it is plucked or struck in a row. It is sung and bowed: women's voices holding the chords
// over a bass line that sinks a half step at a time (D, C#, C, Bb), one voice alone over them that slides
// from note to note, low strings that swell twice in each bar like breathing, and a slow heart under it.
// 6/8 at 54 to the dotted quarter, 16 bars: bars 1-8 closed and quiet, the lone voice coming in at bar 3;
// bars 9-16 the same harmony opened out, the voice an octave nearer the top of its range.
const fs = require("fs"), path = require("path");
const SR = 32000, EIGHTH = 60 / (54 * 3), BAR = EIGHTH * 6, BARS = 16, LEN = BAR * BARS, TAIL = 4;
const out = process.argv[2];
if (!out) throw new Error("output folder?");
const N = Math.floor((LEN + TAIL) * SR), mix = new Float32Array(N);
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
const hz = m => 440 * Math.pow(2, (m - 69) / 12);
const NOTE = { C: 0, "C#": 1, D: 2, Eb: 3, E: 4, F: 5, "F#": 6, G: 7, "G#": 8, A: 9, Bb: 10, B: 11 };
const midi = s => { const m = /^([A-G](?:#|b)?)(-?\d)$/.exec(s); return NOTE[m[1]] + 12 * (+m[2] + 1); };
const clamp01 = v => Math.min(1, Math.max(0, v));
const bell = (t, c, w) => Math.exp(-(((t - c) / w) ** 2));
function blep(t, dt) { if (t < dt) { t /= dt; return t + t - t * t - 1; } if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; } return 0; }
function saw(phase, dt) { return 2 * phase - 1 - blep(phase, dt); }

// A woman's voice without words: a soft pulse and a little breath through three formants. `note(t)` is
// its pitch in Hz and `open(t)` how far the mouth is open, 0 an "oo", .5 an "oh", 1 an "ah".
const VOWEL = [[[330, 60, 1], [800, 90, .22], [2650, 150, .03]], [[480, 70, 1], [880, 90, .4], [2700, 150, .05]], [[800, 90, 1], [1200, 110, .6], [2800, 150, .13]]];
function voice(at, dur, seed, note, open, shape, gain, o = {}) {
  const r = rng(seed), s = Math.floor(at * SR), e = Math.min(N, s + Math.floor(dur * SR));
  const form = [0, 1, 2].map(() => new Biquad("bp", 500, 5)), level = [1, 0, 0], tilt = new Biquad("lp", o.tilt || 1500, .6);
  const rate = (o.rate || 5.2) + r() * .7, depth = o.vib === undefined ? .011 : o.vib, breath = o.breath === undefined ? .12 : o.breath;
  let ph = r(), wob = r() * 6.28, drift = 0, held = 0, last = 0;
  for (let i = Math.max(0, s); i < e; i++) {
    const t = (i - s) / SR;
    if ((i - s) % 32 === 0) {
      const k = Math.min(1.999, Math.max(0, open(t) * 2)), lo = Math.floor(k), m = k - lo;
      for (let j = 0; j < 3; j++) { const A = VOWEL[lo][j], B = VOWEL[lo + 1][j], f = A[0] + (B[0] - A[0]) * m, bw = A[1] + (B[1] - A[1]) * m; form[j].set(f, f / bw); level[j] = A[2] + (B[2] - A[2]) * m; }
    }
    // The waver comes in only once a note has been held a while, and goes when the pitch moves.
    const want = note(t);
    held = Math.abs(want - last) > last * .0004 ? 0 : held + 1 / SR; last = want;
    drift = drift * .9996 + (r() - .5) * .00035;
    wob += 2 * Math.PI * rate / SR;
    const f0 = want * (1 + depth * clamp01((held - (o.after === undefined ? .2 : o.after)) / .35) * Math.sin(wob) + drift), dt = f0 / SR;
    ph += dt; if (ph >= 1) ph -= 1;
    const src = tilt.run(saw(ph, dt)) + (r() * 2 - 1) * breath * (.6 + .4 * Math.cos(2 * Math.PI * ph));
    let y = 0;
    for (let j = 0; j < 3; j++) y += form[j].run(src) * level[j];
    mix[i] += y * shape(t) * gain;
  }
}
function choir(at, dur, seed, notes, open, shape, gain, o = {}) {
  const r = rng(seed * 7 + 3), per = o.per || 3;
  notes.forEach((n, k) => { for (let d = 0; d < per; d++) { const off = 1 + (r() - .5) * .012, late = .05 * r(); voice(at + late, dur - late, seed + 31 * k + 211 * d, () => hz(n) * off, open, shape, gain / per, o); } });
}
// Bowed strings: saws a hair apart behind a filter that opens as the bow leans in.
function strings(at, dur, seed, notes, shape, cutoff, gain) {
  const r = rng(seed), s = Math.floor(at * SR), e = Math.min(N, s + Math.floor(dur * SR)), lp = new Biquad("lp", cutoff, .8);
  const parts = []; for (const n of notes) for (let d = 0; d < 3; d++) parts.push({ f: hz(n) * (1 + (d - 1) * .0045 + (r() - .5) * .002), ph: r(), w: r() * 6.28 });
  for (let i = Math.max(0, s); i < e; i++) {
    const t = (i - s) / SR, a = shape(t);
    if ((i - s) % 32 === 0) lp.set(cutoff * (.5 + .5 * a), .8);
    let v = 0;
    for (const p of parts) { p.w += 2 * Math.PI * 5 / SR; const f = p.f * (1 + .003 * Math.sin(p.w)), dt = f / SR; p.ph += dt; if (p.ph >= 1) p.ph -= 1; v += saw(p.ph, dt); }
    mix[i] += lp.run(v / parts.length) * a * gain;
  }
}
// The heart: two soft low blows, the second lighter.
function heart(at, gain) {
  for (const [late, g, f0] of [[0, 1, 70], [.24, .6, 60]]) {
    const s = Math.floor((at + late) * SR); let ph = 0;
    for (let i = 0; i < SR * .6 && s + i < N; i++) { const t = i / SR, f = 36 + (f0 - 36) * Math.exp(-t / .05); ph += 2 * Math.PI * f / SR; mix[s + i] += (Math.sin(ph) + .25 * Math.sin(ph * 2)) * Math.min(1, t / .006) * Math.exp(-t / .11) * g * gain; }
  }
}
// A gong struck soft and far down, with no edge to the blow.
function gong(at, f, gain) {
  const s = Math.floor(at * SR);
  for (const [k, a, d, late] of [[1, .7, 1.6, .02], [2.09, .5, 1.3, .1], [2.76, .4, 1.1, .1], [3.41, .3, .9, .12], [4.23, .2, .8, .14], [5.37, .14, .6, .25], [6.71, .1, .5, .25]]) {
    const w = 2 * Math.PI * f * k / SR;
    for (let i = 0; i < SR * d * 6 && s + i < N; i++) { const t = i / SR; mix[s + i] += Math.sin(w * i) * Math.min(1, t / late) * Math.exp(-t / d) * a * gain; }
  }
}
// Air through a moving filter: a breath, or the wind of the place.
function air(at, dur, seed, tone, q, shape, gain) {
  const r = rng(seed), f = new Biquad("bp", 500, q), s = Math.floor(at * SR), e = Math.min(N, s + Math.floor(dur * SR));
  for (let i = Math.max(0, s); i < e; i++) { const t = (i - s) / SR; if ((i - s) % 16 === 0) f.set(tone(t), q); mix[i] += f.run(r() * 2 - 1) * shape(t) * gain; }
}

// The harmony, one chord to the bar, eight bars said twice: the bass sinking under a held D minor, then
// round by G minor and the dominant with its flat ninth.
const BASS = ["D2", "C#2", "C2", "Bb1", "G1", "A1", "D2", "A1"];
const CHORD = [["D4", "F4", "A4"], ["C#4", "F4", "A4"], ["C4", "F4", "A4"], ["D4", "F4", "A4"], ["D4", "G4", "Bb4"], ["C#4", "E4", "G4", "Bb4"], ["D4", "F4", "A4"], ["C#4", "E4", "A4"]];
const LOW = [["D3", "A3"], ["C#3", "A3"], ["C3", "A3"], ["Bb2", "F3"], ["G2", "D3"], ["A2", "E3"], ["D3", "A3"], ["A2", "E3"]];
// The lone voice: [note, eighth it starts on, eighths it lasts] in each bar.
const LINE = [
  [], [],
  [["A4", 0, 4], ["G4", 4, 2]], [["F4", 0, 3], ["E4", 3, 1], ["D4", 4, 2]],
  [["Bb4", 0, 4], ["A4", 4, 2]], [["G4", 0, 2], ["F4", 2, 1], ["E4", 3, 3]],
  [["D4", 0, 5]], [["C#4", 0, 2], ["E4", 2, 2], ["A4", 4, 2]],
  [["D5", 0, 4], ["C#5", 4, 1], ["D5", 5, 1]], [["E5", 0, 3], ["C#5", 3, 3]],
  [["C5", 0, 2], ["D5", 2, 1], ["C5", 3, 1], ["A4", 4, 2]], [["Bb4", 0, 2], ["A4", 2, 4]],
  [["G4", 0, 2], ["Bb4", 2, 2], ["D5", 4, 2]], [["C#5", 0, 3], ["Bb4", 3, 1], ["A4", 4, 2]],
  [["D5", 0, 5]], [["A4", 0, 2], ["G4", 2, 1], ["F4", 3, 1], ["E4", 4, 2]]];

for (let bar = 0; bar < BARS; bar++) {
  const t0 = bar * BAR, q = bar % 8, full = bar >= 8, HALF = EIGHTH * 3;
  // The court's voices hold the chord, each bar's running on under the next.
  choir(t0 - .25, BAR + .9, 100 + bar, CHORD[q].map(midi), t => (full ? .45 : .12) + .2 * bell(t, BAR * .5, BAR * .3), t => clamp01(t / .7) * clamp01((BAR + .9 - t) / .8), full ? .62 : .44, { vib: .007, breath: .2, tilt: full ? 1700 : 1300 });
  if (full) choir(t0 - .25, BAR + .9, 300 + bar, CHORD[q].slice(-2).map(n => midi(n) + 12), t => .5, t => clamp01(t / .9) * clamp01((BAR + .9 - t) / .8) * .8, .16, { per: 2, vib: .008, breath: .25, tilt: 1700 });
  // The bass, bowed: it leans in to each bar and lets go.
  strings(t0, BAR + .3, 500 + bar, [midi(BASS[q]), midi(BASS[q]) + 12], t => clamp01(t / .35) * (.75 + .25 * bell(t, .5, .5)) * clamp01((BAR + .3 - t) / .4), 420, full ? .62 : .52);
  // Low strings swell twice in the bar, the second lighter: in, and out.
  strings(t0, HALF + .25, 700 + bar, LOW[q].map(midi), t => bell(t, HALF * .45, HALF * .33), full ? 1500 : 1100, full ? .5 : .36);
  strings(t0 + HALF, HALF + .25, 900 + bar, [midi(LOW[q][1]), midi(CHORD[q][1])], t => bell(t, HALF * .45, HALF * .33), full ? 1500 : 1100, full ? .36 : .24);
  // The heart, once a bar; in the second half it comes twice.
  heart(t0, full ? .9 : .75);
  if (full) heart(t0 + HALF, .55);
  // A breath drawn through the bar and let go.
  air(t0, BAR, 1100 + bar, t => 1300 + 900 * bell(t, BAR * .3, BAR * .22) - 300 * bell(t, BAR * .75, BAR * .2), 1.3, t => .7 * bell(t, BAR * .28, BAR * .17) + bell(t, BAR * .75, BAR * .2), full ? .05 : .035);
  if (q === 0) gong(t0, hz(midi("D2")), bar === 0 ? .3 : .38);
  // The lone voice, one breath to a bar, sliding from each note to the next.
  const notes = LINE[bar];
  if (notes.length) {
    const first = notes[0][1] * EIGHTH, lastN = notes[notes.length - 1], end = (lastN[1] + lastN[2]) * EIGHTH, dur = end - first;
    const pitch = t => {
      const at = t + first; let k = 0;
      while (k + 1 < notes.length && at >= notes[k + 1][1] * EIGHTH) k++;
      const here = midi(notes[k][0]), since = at - notes[k][1] * EIGHTH;
      const from = k > 0 ? midi(notes[k - 1][0]) : here - (full ? 1.2 : .7), glide = k > 0 ? .13 : .16, u = clamp01(since / glide);
      return hz(from + (here - from) * u * u * (3 - 2 * u));
    };
    voice(t0 + first, dur + .35, 1300 + bar, pitch, t => (full ? .75 : .4) + .2 * bell(t, dur * .4, dur * .3), t => clamp01(t / .16) * clamp01((dur + .3 - t) / .32) * (.8 + .2 * bell(t, dur * .45, dur * .35)), full ? .95 : .7, { vib: .013, after: .28, breath: .2, tilt: full ? 2100 : 1700 });
  }
}
// A low wind under all of it that never stops.
{ const r = rng(77), lp = new Biquad("lp", 160, .8); for (let i = 0; i < N; i++) { const t = i / SR; mix[i] += lp.run(r() * 2 - 1) * .06 * (.75 + .25 * Math.sin(2 * Math.PI * t / (BAR * 4))); } }

// The hall round it.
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
const song = reverb(mix, .7, .88, .3);
// Fold the tail back over the start so the loop runs on without a seam.
const L = Math.floor(LEN * SR), loop = new Float32Array(L);
for (let i = 0; i < L; i++) loop[i] = song[i] + (i < N - L ? song[L + i] : 0);
const hp = new Biquad("hp", 28, .7);
for (let pass = 0; pass < 2; pass++) for (let i = 0; i < L; i++) { const v = hp.run(loop[i]); if (pass) loop[i] = v; }
let peak = 0; for (const v of loop) peak = Math.max(peak, Math.abs(v));
const g = .85 / peak, data = Buffer.alloc(L * 2); let rms = 0;
for (let i = 0; i < L; i++) { const v = Math.tanh(loop[i] * g * 1.1) / Math.tanh(1.1); rms += v * v; data.writeInt16LE(Math.round(Math.max(-1, Math.min(1, v)) * 32767), i * 2); }
const h = Buffer.alloc(44);
h.write("RIFF", 0); h.writeUInt32LE(36 + data.length, 4); h.write("WAVE", 8); h.write("fmt ", 12); h.writeUInt32LE(16, 16);
h.writeUInt16LE(1, 20); h.writeUInt16LE(1, 22); h.writeUInt32LE(SR, 24); h.writeUInt32LE(SR * 2, 28); h.writeUInt16LE(2, 32); h.writeUInt16LE(16, 34);
h.write("data", 36); h.writeUInt32LE(data.length, 40);
fs.writeFileSync(path.join(out, "Court.wav"), Buffer.concat([h, data]));
console.log("Court", LEN.toFixed(1) + "s", "rms", Math.round(Math.sqrt(rms / L) * 32767));
