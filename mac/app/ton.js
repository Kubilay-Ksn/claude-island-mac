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
const { PI, exp, sin, sqrt, min } = Math, KLAENGE = ['tief', 'hell', 'wasser'];      // Tief ist Hell, alles um denselben Faktor tiefer
const LEITER = [1, 1.125, 1.25, 1.5, 1.6875], stufe = i => LEITER[i % 5] * 2 ** Math.floor(i / 5);      // Pentatonik, passt zu den Meldetönen
function tropfenWav(ende, klang = 'tief') {
  const wasser = klang === 'wasser', tiefe = klang === 'hell' ? 1 : .72, n = Math.floor(RATE * (ende ? 2.95 : wasser ? 3.1 : 2.6)), a = [new Float64Array(n), new Float64Array(n)]; let saat = 5; const z = () => (saat = (saat * 16807) % 2147483647) / 2147483647;
  const misch = (i, v, l, r) => { a[0][i] += v * l; a[1][i] += v * r; }, links = s => sqrt(.5 - s * .4);
  // mm: Größe der Blase.  zug: wie weit der Ton hochzieht
  const plopp = (ab, mm, laut, zug, seite, anlauf = 1.6) => {
    const r = mm / 1000, f = 3 / r, daempf = .66 * (.13 / r + .0072 * r ** -1.5), steigt = zug * daempf, n0 = Math.floor(ab * RATE), lang = min(n - n0, Math.floor(8 / daempf * RATE)); let p = z() * .4;
    for (let i = 0; i < lang; i++) { const x = i / RATE; p += 2 * PI * min(f * 2.4, f * (1 + steigt * x)) / RATE; misch(n0 + i, laut * (1 - exp(-x * f * anlauf)) * exp(-x * daempf) * sin(p), links(seite), links(-seite)); }
  };
  // Leises Auftippen, kurz darauf die große Blase, dann eine kleine hinterher
  const tropf = (ab, mm, laut, seite) => {
    let t1 = 0, t2 = 0; const o = Math.floor((ab - .022) * RATE); for (let i = 0; i < 490 && o + i < n; i++) { t1 += (z() * 2 - 1 - t1) * .5; t2 += (t1 - t2) * .06; misch(o + i, (t1 - t2) * laut * .16 * exp(-i / RATE * 520), 1, 1); }
    plopp(ab, mm, laut, .27, seite); plopp(ab + .045 + z() * .03, mm * .55, laut * .22, .22, -seite * .5);
  };
  // Tropfen für Tief und Hell: singt klarer als eine echte Blase
  const plitsch = (ab, f, laut, kurz, hub, seite) => {
    const n0 = Math.floor(ab * RATE), lang = min(n - n0, Math.floor(7 / kurz * RATE));
    for (let i = 0; i < lang; i++) { const x = i / RATE, p = 2 * PI * f * tiefe * (x + hub * (x + (exp(-x * 22) - 1) / 22)); misch(n0 + i, laut * (1 - exp(-x * 700)) * exp(-x * kurz) * (sin(p) + .16 * sin(2 * p) * exp(-x * kurz)), links(seite), links(-seite)); }
  };
  const perlen = (von, bis, zahl, laut, abnehmend) => { for (let i = 0; i < zahl; i++) { let q = z(); if (abnehmend) q *= q; plopp(von + (bis - von) * q, 1.3 + z() * z() * 3.4, laut * (.3 + .7 * z()) * (abnehmend ? 1 - .7 * q : 1), .08, z() * 1.8 - .9); } };
  // „Bloop“: Der Ton sackt kurz ab und zieht dann rund nach oben, wie eine große Blase, die hochkommt. Weicher Anfang, kein Klatschen
  const bloop = (ab, f0, hoch, dauer, laut, seite) => {
    let p = 0; const n0 = Math.floor(ab * RATE), lang = min(n - n0, Math.floor(dauer * 3.2 * RATE));
    for (let i = 0; i < lang; i++) {
      const x = i / RATE / dauer, q = min(1, x); p += 2 * PI * f0 * (1 + .55 * exp(-x * 9) + (hoch - 1) * q * q * (3 - 2 * q)) / RATE;
      misch(n0 + i, laut * (1 - exp(-x * x * 90)) * (x < .55 ? 1 : exp(-((x - .55) ** 2) * 5.5)) * (sin(p) + .22 * sin(2 * p) + .06 * sin(3 * p)), links(seite), links(-seite));
    }
  };
  // Der dicke Tropfen taucht ein: ein großer Bloop, zwei kleine hinterher, darunter leise strömendes Wasser
  const eintauchen = (auf, tief, rauschen) => {
    bloop(auf - .02, tief, 2.7, .25, .95, 0); bloop(auf + .27, tief * 1.7, 2.3, .15, .26, -.45); bloop(auf + .45, tief * 2.3, 2.1, .11, .14, .5);
    for (const k of a) { let t1 = 0, t2 = 0, h = 0; for (let i = 0; i < RATE * .9; i++) { const x = i / RATE, g = .03 + .05 * exp(-x * 5); t1 += (z() * 2 - 1 - t1) * g; t2 += (t1 - t2) * g; h += (t2 - h) * .04; k[Math.floor(auf * RATE) + i] += (t2 - h) * rauschen * (1 - exp(-x * 11)) * exp(-x * 5); } }
  };
  const auf = .88, A = Math.floor(auf * RATE);
  if (!ende && wasser) {
    // Kleine Tropfen zuerst, mit der wachsenden Pille wird jeder etwas tiefer
    for (let i = 0; i < 18; i++) tropf(.82 + i * .045 + z() * .025, 4.4 + i * .2 + z() * 1.8, .2 + .1 * z() + (i % 4 ? 0 : .1), (i % 2 ? 1 : -1) * (1 - i / 20));
    perlen(.85, 1.75, 34, .035, false); tropf(1.7, 14.5, .85, 0); plopp(1.86, 7.5, .16, .2, .5);
  } else if (!ende) {
    for (let i = 0; i < 18; i++) plitsch(.82 + i * .045 + z() * .02, 329.63 * stufe(Math.floor(i * 11 / 17)), .1 + .006 * i, 17 - i * .3, .5, (i % 2 ? 1 : -1) * (1 - i / 20));
    plitsch(1.66, 164.81, .62, 7.5, .9, 0); plitsch(1.69, 659.26, .13, 5, .02, -.4); plitsch(1.72, 987.77, .1, 4.5, .02, .4);
  } else if (wasser) {
    let t0 = 0; for (let i = Math.floor(.3 * RATE); i < A; i++) { const f = (i / RATE - .3) / (auf - .3); t0 += (z() * 2 - 1 - t0) * .035; misch(i, .22 * t0 * f * f, 1, 1); }      // Luftzug beim Fallen
    eintauchen(auf, 118, .5); perlen(auf + .12, auf + 1, 70, .05, true);
    for (let i = 0; i < 11; i++) { const q = i / 10; tropf(auf + .38 + .85 * q ** .9 + z() * .05, 4.2 + z() * 4.5, (.3 - .17 * q) * (.65 + .35 * z()), z() * 1.7 - .85); }
  } else {
    let ph = 0; for (let i = Math.floor(.26 * RATE); i < A; i++) { const f = (i / RATE - .26) / (auf - .26); ph += 2 * PI * (820 - 600 * f * f) * tiefe / RATE; misch(i, .1 * sin(ph) * sin(PI * f ** 1.6), 1, 1); }
    eintauchen(auf, 138 * tiefe, .4); perlen(auf + .12, auf + .95, 45, .035, true);
    for (let i = 0; i < 16; i++) { const q = i / 15; plitsch(auf + .38 + .87 * q ** .85 + z() * .035, 493.88 * stufe(Math.floor(z() * 9)), (.15 - .1 * q) * (.6 + .4 * z()), 20, .5, z() * 1.8 - .9); }
  }
  if (wasser) {
    // Hall eines kleinen gekachelten Raums, gut eine Sekunde lang
    const vor = Math.floor(RATE * .014), mono = a[0].map((v, i) => (v + a[1][i]) / 2);
    a.forEach((k, c) => {
      const nass = new Float64Array(n);
      for (const d0 of [1557, 1617, 1491, 1422, 1277, 1356]) { const d = d0 + c * 23, s = new Float64Array(d); let t = 0; for (let i = vor, j = 0; i < n; i++) { const v = s[j]; t += (v - t) * .62; s[j] = mono[i - vor] + t * .84; nass[i] += v / 6; if (++j === d) j = 0; } }
      for (const d0 of [225, 556, 441]) { const d = d0 + c * 23, s = new Float64Array(d); for (let i = 0, j = 0; i < n; i++) { const v = s[j], x = nass[i]; s[j] = x + v * .5; nass[i] = v - x; if (++j === d) j = 0; } }
      for (let i = 0; i < n; i++) k[i] += nass[i] * .42;
    });
  } else a.forEach((k, c) => {      // ein kleiner, heller Raum
    const nass = new Float64Array(n);
    for (const d0 of [1309, 1637, 1811, 1931]) { const d = d0 + c * 37, s = new Float64Array(d); let t = 0; for (let i = 0, j = 0; i < n; i++) { const v = s[j]; t += (v - t) * .55; s[j] = k[i] + t * .74; nass[i] += v; if (++j === d) j = 0; } }
    for (let i = 0; i < n; i++) k[i] += nass[i] * .07;
  });
  let max = 1e-9; for (const k of a) for (const v of k) max = Math.max(max, Math.abs(v));
  const b = huelle(n, 2), pegel = wasser ? .55 : .5, aus = RATE * (wasser ? .4 : .25); for (let i = 0; i < n; i++) for (let c = 0; c < 2; c++) b.writeInt16LE(Math.round(a[c][i] / max * pegel * min(1, (n - i) / aus) * 32767), 44 + i * 4 + c * 2);
  return b;
}

const ARTEN = { fertig: 0, braucht: 1, start: 2, ende: 3 };
function spiele(art, ordner, modul, klang) {
  const nr = ARTEN[art] + (art === 'start' || art === 'ende' ? 2 * Math.max(0, KLAENGE.indexOf(klang)) : 0),      // jede Fassung hat ihren eigenen Platz
     d = path.join(ordner, (nr < 2 ? 'ton-' + art : `tropfen-3-${klang}-${art}`) + '.wav');
  if (!fs.existsSync(d)) fs.writeFileSync(d, nr < 2 ? wav(art) : tropfenWav(art === 'ende', klang));
  return !!modul && modul.ton(nr, d);
}
module.exports = { spiele, wav, tropfenWav, KLAENGE };
