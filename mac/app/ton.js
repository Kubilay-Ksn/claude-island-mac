'use strict';
// Die Töne als WAV-Datei. Abgespielt werden sie vom Tondienst von macOS (glas.c), nicht von der App selbst: Sonst fragt macOS je nach Gerät nach dem Mikrofon.
const fs = require('fs'), path = require('path');
const RATE = 44100;

function huelle(n, kanaele) {
  const b = Buffer.alloc(44 + n * 2 * kanaele), laenge = n * 2 * kanaele;
  b.write('RIFF', 0); b.writeUInt32LE(36 + laenge, 4); b.write('WAVEfmt ', 8); b.writeUInt32LE(16, 16); b.writeUInt16LE(1, 20); b.writeUInt16LE(kanaele, 22);
  b.writeUInt32LE(RATE, 24); b.writeUInt32LE(RATE * 2 * kanaele, 28); b.writeUInt16LE(2 * kanaele, 32); b.writeUInt16LE(16, 34); b.write('data', 36); b.writeUInt32LE(laenge, 40);
  return b;
}
function wav(art) {
  const [toene, abstand] = art === 'fertig' ? [[659.3, 987.8], .11] : [[880, 1174.7, 880], .13];
  const n = Math.ceil(RATE * (.8 + abstand * (toene.length - 1))), b = huelle(n, 1);
  for (let k = 0; k < n; k++) {
    let w = 0;
    toene.forEach((f, i) => {
      const t = k / RATE - .03 - i * abstand; if (t < 0 || t > .75) return;
      for (const [mal, laut] of [[1, .2], [2, .05]]) w += Math.sin(2 * Math.PI * f * mal * t) * (t < .005 ? laut * t / .005 : laut * Math.pow(.0005 / laut, Math.min(1, (t - .005) / .695)));
    });
    b.writeInt16LE(Math.round(Math.max(-1, Math.min(1, w)) * 32767), 44 + k * 2);
  }
  return b;
}

// ---------- Tropfen ----------
// Gerechnet nach dem, was bei einem Wassertropfen wirklich klingt: Er reißt eine Luftblase mit unter Wasser, und die schwingt. Je größer, desto tiefer,
// und weil sie nach oben steigt, zieht der Ton kurz hoch: „plopp“. Zeiten wie in tropfen.js. Übertragen aus Tropfen.cs der Windows-Fassung.
function tropfenWav(ende) {
  const n = Math.floor(RATE * (ende ? 2.95 : 3.1)), a = [new Float64Array(n), new Float64Array(n)]; let saat = 5; const z = () => (saat = (saat * 16807) % 2147483647) / 2147483647, { PI, exp, sin, sqrt, min } = Math;
  // mm: Größe der Blase.  zug: wie weit der Ton hochzieht
  const plopp = (ab, mm, laut, zug, seite, anlauf = 1.6) => {
    const r = mm / 1000, f = 3 / r, daempf = .66 * (.13 / r + .0072 * r ** -1.5), steigt = zug * daempf, l = sqrt(.5 - seite * .4), re = sqrt(.5 + seite * .4), n0 = Math.floor(ab * RATE), lang = min(n - n0, Math.floor(8 / daempf * RATE)); let p = z() * .4;
    for (let i = 0; i < lang; i++) { const x = i / RATE; p += 2 * PI * min(f * 2.4, f * (1 + steigt * x)) / RATE; const v = laut * (1 - exp(-x * f * anlauf)) * exp(-x * daempf) * sin(p); a[0][n0 + i] += v * l; a[1][n0 + i] += v * re; }
  };
  // Leises Auftippen, kurz darauf die große Blase, dann eine kleine hinterher
  const tropf = (ab, mm, laut, seite) => {
    let t1 = 0, t2 = 0; const o = Math.floor((ab - .022) * RATE); for (let i = 0; i < 490 && o + i < n; i++) { t1 += (z() * 2 - 1 - t1) * .5; t2 += (t1 - t2) * .06; const v = (t1 - t2) * laut * .16 * exp(-i / RATE * 520); a[0][o + i] += v; a[1][o + i] += v; }
    plopp(ab, mm, laut, .27, seite); plopp(ab + .045 + z() * .03, mm * .55, laut * .22, .22, -seite * .5);
  };
  const perlen = (von, bis, zahl, laut, abnehmend) => { for (let i = 0; i < zahl; i++) { let q = z(); if (abnehmend) q *= q; plopp(von + (bis - von) * q, 1.3 + z() * z() * 3.4, laut * (.3 + .7 * z()) * (abnehmend ? 1 - .7 * q : 1), .08, z() * 1.8 - .9); } };
  if (!ende) {
    // Kleine Tropfen zuerst, mit der wachsenden Pille wird jeder etwas tiefer
    for (let i = 0; i < 18; i++) tropf(.82 + i * .045 + z() * .025, 4.4 + i * .2 + z() * 1.8, .2 + .1 * z() + (i % 4 ? 0 : .1), (i % 2 ? 1 : -1) * (1 - i / 20));
    perlen(.85, 1.75, 34, .035, false); tropf(1.7, 14.5, .85, 0); plopp(1.86, 7.5, .16, .2, .5);
  } else {
    const auf = .88, A = Math.floor(auf * RATE); let t0 = 0;
    for (let i = Math.floor(.3 * RATE); i < A; i++) { const f = (i / RATE - .3) / (auf - .3); t0 += (z() * 2 - 1 - t0) * .035; a[0][i] += .22 * t0 * f * f; a[1][i] += .22 * t0 * f * f; }      // Luftzug beim Fallen
    // Der dicke Tropfen taucht weich ein: große Blasen, die ineinander übergehen und nach oben gluckern, kein Klatschen
    plopp(auf - .01, 24, .62, .3, 0, .35); plopp(auf + .075, 17, .55, .32, -.25, .5); plopp(auf + .17, 13, .4, .32, .3, .6); plopp(auf + .275, 10, .27, .3, -.35, .8); plopp(auf + .37, 8, .17, .28, .4, .8);
    for (const k of a) { let t1 = 0, t2 = 0, h = 0; for (let i = 0; i < RATE * .7; i++) { const x = i / RATE, g = .035 + .05 * exp(-x * 6); t1 += (z() * 2 - 1 - t1) * g; t2 += (t1 - t2) * g; h += (t2 - h) * .04; k[A + i] += (t2 - h) * .55 * (1 - exp(-x * 14)) * exp(-x * 6); } }
    perlen(auf + .04, auf + .95, 80, .05, true);
    for (let i = 0; i < 11; i++) { const q = i / 10; tropf(auf + .2 + .98 * q ** .9 + z() * .05, 4.2 + z() * 4.5, (.3 - .17 * q) * (.65 + .35 * z()), z() * 1.7 - .85); }
  }
  // Hall eines kleinen gekachelten Raums, gut eine Sekunde lang
  const vor = Math.floor(RATE * .014), mono = a[0].map((v, i) => (v + a[1][i]) / 2);
  a.forEach((k, c) => {
    const nass = new Float64Array(n);
    for (const d0 of [1557, 1617, 1491, 1422, 1277, 1356]) { const d = d0 + c * 23, s = new Float64Array(d); let t = 0; for (let i = vor, j = 0; i < n; i++) { const v = s[j]; t += (v - t) * .62; s[j] = mono[i - vor] + t * .84; nass[i] += v / 6; if (++j === d) j = 0; } }
    for (const d0 of [225, 556, 441]) { const d = d0 + c * 23, s = new Float64Array(d); for (let i = 0, j = 0; i < n; i++) { const v = s[j], x = nass[i]; s[j] = x + v * .5; nass[i] = v - x; if (++j === d) j = 0; } }
    for (let i = 0; i < n; i++) k[i] += nass[i] * .42;
  });
  let max = 1e-9; for (const k of a) for (const v of k) max = Math.max(max, Math.abs(v));
  const b = huelle(n, 2); for (let i = 0; i < n; i++) for (let c = 0; c < 2; c++) b.writeInt16LE(Math.round(a[c][i] / max * .55 * min(1, (n - i) / (RATE * .4)) * 32767), 44 + i * 4 + c * 2);
  return b;
}

const ARTEN = { fertig: 0, braucht: 1, start: 2, ende: 3 };
function spiele(art, ordner, modul) {
  const nr = ARTEN[art], d = path.join(ordner, (nr < 2 ? 'ton-' + art : 'tropfen-2-' + art) + '.wav');
  if (!fs.existsSync(d)) fs.writeFileSync(d, nr < 2 ? wav(art) : tropfenWav(art === 'ende'));
  return !!modul && modul.ton(nr, d);
}
module.exports = { spiele, wav, tropfenWav };
