'use strict';
// Töne über das in macOS eingebaute afplay. Bewusst nicht über Chromium: Dessen Tonausgabe lässt macOS je nach Gerät nach dem Mikrofon fragen.
const { execFile } = require('child_process'), fs = require('fs'), path = require('path');
const RATE = 44100;

function wav(art) {
  const [toene, abstand] = art === 'fertig' ? [[659.3, 987.8], .11] : [[880, 1174.7, 880], .13];
  const n = Math.ceil(RATE * (.8 + abstand * (toene.length - 1))), b = Buffer.alloc(44 + n * 2);
  b.write('RIFF', 0); b.writeUInt32LE(36 + n * 2, 4); b.write('WAVEfmt ', 8); b.writeUInt32LE(16, 16); b.writeUInt16LE(1, 20); b.writeUInt16LE(1, 22);
  b.writeUInt32LE(RATE, 24); b.writeUInt32LE(RATE * 2, 28); b.writeUInt16LE(2, 32); b.writeUInt16LE(16, 34); b.write('data', 36); b.writeUInt32LE(n * 2, 40);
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
function spiele(art, ordner) {
  if (process.platform !== 'darwin') return;
  const d = path.join(ordner, 'ton-' + art + '.wav');
  try { if (!fs.existsSync(d)) fs.writeFileSync(d, wav(art)); execFile('/usr/bin/afplay', [d], { timeout: 5000 }, () => { }); } catch { }
}
module.exports = { spiele, wav };
