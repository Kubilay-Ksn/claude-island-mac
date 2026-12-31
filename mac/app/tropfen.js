'use strict';
// Start: Die Island setzt sich aus Glastropfen zusammen.  Beenden: Sie fällt als Tropfen bis an den unteren Bildschirmrand und zerplatzt.
// Hier nur die Rechnung. Das Glas dazu macht macOS selbst (glas.c). Übertragen aus Tropfen.cs der Windows-Fassung.
const STARTDAUER = 1.75, PILLE = { b: 200, h: 34 }, MAX = 32;
const weich = (v, b, t) => { t = Math.max(0, Math.min(1, (t - v) / (b - v))); return t * t * (3 - 2 * t); };
const zufall = n => () => (n = (n * 16807) % 2147483647) / 2147483647;
const blase = (x, y, b, h, r) => ({ x: x - b / 2, y: y - h / 2, b, h, r: Math.max(.5, Math.min(r, b / 2, h / 2)) });

// x, y: Mitte der fertigen Pille
function sammeln(t, x, y) {
  if (t > STARTDAUER) return null;
  const l = [], z = zufall(7), n = 18; let voll = 0, ruck = 0;
  for (let i = 0; i < n; i++) {
    const seite = i % 2 ? 1 : -1, sx = seite * (40 + z() * 190), sy = 35 + z() * 165, r = 7 + z() * 11, ziel = (z() - .5) * 110, ab = i * .045 + z() * .04, dreh = seite * (20 + z() * 45), s = (t - ab) / .8;
    if (s <= 0) continue;
    if (s >= 1) { voll += 1 / n; const seit = t - ab - .8; ruck += Math.exp(-seit * 9) * Math.sin(seit * 26) * .9; continue; }
    const e = s * s * (2.6 * s - 1.6) * .35 + s * s * s * .65, bogen = Math.sin(Math.PI * s) * dreh; let da = Math.min(1, s * 5); da *= 2 - da;
    l.push(blase(x + sx + (ziel - sx) * e + bogen * .5, y + sy * (1 - e) + Math.abs(bogen) * .25, 2 * r * da, 2 * r * da * (1 + .35 * e * (1 - e)), r * da));
  }
  if (voll > 0) {
    const w = weich(0, 1, Math.min(1, voll * 1.05)); ruck *= 1 - weich(STARTDAUER - .25, STARTDAUER, t);
    l.unshift(blase(x, y, 22 + (PILLE.b - 22) * w + ruck * 5, 22 + (PILLE.h - 22) * Math.min(1, w * 1.6) - ruck * 2, 99));
  }
  return l;
}

// Fall ab der jetzigen Pille (Mitte x, y; Maße b, h, r) bis zum Boden.  null = vorbei
function fallen(t, x, y, b, h, r, boden) {
  const hol = .26, fall = .62, dick = 46, unten = boden - dick * .5, l = [];
  if (t < hol + fall) {
    // erst zusammenziehen und kurz nach oben ausholen, dann fallen und dabei länger werden
    const m = weich(0, hol + .16, t), hoch = Math.sin(Math.PI * Math.min(1, t / hol)) * -7, f = Math.max(0, t - hol) / fall, zug = 1 + .55 * f;
    l.push(blase(x, y + hoch + (unten - y) * f * f, b + (dick * 1.12 / zug - b) * m, h + (dick * zug - h) * m, r + (dick - r) * m));
    if (f > .12) for (let i = 1; i < 4; i++) { const g = f - .055 * i; if (g > 0) l.push(blase(x + Math.sin(i * 2.4 + 1) * 5, y + (unten - y) * g * g - dick * .35 * i, 13 - 3 * i, 15 - 3 * i, 9)); }
    return l;
  }
  const p = t - hol - fall; if (p > 1.25) return null;
  const hh = (46 * Math.exp(-p * 7) + 7) * (1 - weich(.35, 1, p)); if (hh > .8) l.push(blase(x, boden - hh * .3, (60 + 210 * (1 - Math.exp(-p * 9))) * (1 - .35 * weich(.45, 1, p)), hh, 99));
  const z = zufall(11), n = 26;
  for (let i = 0; i < n; i++) {
    const w = Math.PI * (.1 + .8 * (i + z()) / n), v = 300 + z() * 720, gr = (3.2 + z() * z() * 13) * (1 - weich(.75, 1.2, p)), vx = Math.cos(w) * v * .75, vy = Math.sin(w) * v, py = boden - 6 - (vy * p - 1150 * p * p);
    if (gr < .6 || py > boden + gr) continue;
    const tempo = Math.min(1.35, 1 + Math.abs(vy - 2300 * p) / 2600); l.push(blase(x + vx * p, py, 2 * gr / Math.sqrt(tempo), 2 * gr * tempo, gr));
  }
  return l;
}

// Für glas.c: fünf Zahlen je Tropfen, y von unten wie in macOS
function alsZahlen(l, hoehe) {
  const a = new Float64Array(Math.min(MAX, l.length) * 5);
  l.slice(0, MAX).forEach((t, i) => a.set([t.x, hoehe - t.y - t.h, t.b, t.h, t.r], i * 5));
  return Buffer.from(a.buffer);
}

module.exports = { sammeln, fallen, alsZahlen, STARTDAUER, PILLE };
