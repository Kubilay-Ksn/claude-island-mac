'use strict';
// Zeichnet die Pille. Alle Texte kommen aus Chats und werden nur als Text eingesetzt, nie als HTML.
const BREITE = 460, RAND = 8, $ = id => document.getElementById(id);
const insel = $('insel'), halter = $('halter'), leuchte = $('leuchte'), schimmer = $('schimmer');
const FARBE = { wartet: 'var(--orange)', fertig: 'var(--gruen)', fehler: 'var(--rot)', arbeitet: 'var(--blau)' };
const ruhig = matchMedia('(prefers-reduced-motion: reduce)');
let stand = { modus: 'weg' }, uhren = [], letzteMeldung = 0;

function el(klasse, text, ...kinder) { const e = document.createElement('div'); e.className = klasse; if (text != null) e.textContent = text; e.append(...kinder.filter(Boolean)); return e; }
function zeilen(klasse, text, n) { const e = el(klasse + ' t mehr', text); e.style.setProperty('--n', n); return e; }
function klick(e, f) { e.classList.add('klick'); e.addEventListener('click', x => { x.stopPropagation(); if (!gezogen) f(); }); return e; }
function svg(art, w, kinder) { const e = document.createElementNS('http://www.w3.org/2000/svg', art); for (const k in w) e.setAttribute(k, w[k]); e.append(...(kinder || [])); return e; }
function dauer(ms) { const s = Math.floor(ms / 1000), m = Math.floor(s / 60); return s < 60 ? Math.max(1, s) + ' Sek' : m < 60 ? m + ' Min' : Math.floor(m / 60) + ' Std ' + m % 60 + ' Min'; }
function uhr(a, klasse) { const e = el(klasse), f = () => { e.textContent = a.ungelesen ? 'vor ' + dauer(Date.now() - a.ende) : dauer(Date.now() - a.beginn); }; f(); uhren.push(f); return e; }

// ---------- Bausteine ----------
const ZEICHEN = { fertig: 'M.29 .52 L.44 .67 L.71 .35', fehler: 'M.34 .34 L.66 .66 M.66 .34 L.34 .66', wartet: 'M.5 .26 L.5 .54 M.5 .73 L.5 .735', arbeitet: 'M.5 .5 L.5 .505' };
function punkt(z, d, extra) {
  const m = svg('g', { class: 'mitte' }, [svg('circle', { cx: .5, cy: .5, r: .5, fill: FARBE[z] }), svg('path', { d: ZEICHEN[z], class: z === 'fertig' ? 'haken' : '', pathLength: 1, fill: 'none', stroke: '#000', 'stroke-width': .115, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' })]);
  return svg('svg', { class: 'ring ' + (extra || ''), width: d, height: d, viewBox: '0 0 1 1' }, extra ? [svg('circle', { class: 'welle', cx: .5, cy: .5, r: .48, fill: 'none', stroke: FARBE[z], 'stroke-width': .047 }), m] : [m]);
}
// Ring: füllt sich mit den erledigten Schritten; ohne Aufgabenliste dreht er sich
function ring(a, d) {
  if (a.zustand !== 'arbeitet') { const p = punkt(a.zustand, d); if (a.zustand === 'wartet') p.firstChild.classList.add('blinkt'); return p; }
  const dick = Math.max(2.5, d / 8), r = (d - dick) / 2, m = d / 2, n = a.schritte.length, teil = n ? Math.max(.05, Math.min(.999, erledigt(a) / n)) : .28;
  const w = { cx: m, cy: m, r, fill: 'none', 'stroke-width': dick };
  const bogen = svg('g', { class: n ? '' : 'dreht' }, [svg('circle', { ...w, stroke: 'var(--blau)', 'stroke-linecap': 'round', pathLength: 1, 'stroke-dasharray': teil + ' 1', transform: `rotate(-90 ${m} ${m})` })]);
  return svg('svg', { class: 'ring', width: d, height: d }, [svg('circle', { ...w, stroke: 'var(--spur)' }), bogen, ...(n ? [svg('circle', { class: 'blinkt', cx: m, cy: m, r: d * .15, fill: 'var(--blau)' })] : [])]);
}
const erledigt = a => a.schritte.filter(s => s.status === 'completed').length;

function kompakt(alle) {
  const a = alle[0], jetzt = a.schritte.find(s => s.status === 'in_progress'); let text, farbe = '';
  if (a.zustand === 'wartet') { text = a.warteArt; farbe = ' wartet'; }
  else if (a.ungelesen) { text = (a.zustand === 'fehler' ? 'Hängt: ' : 'Fertig: ') + a.titel; farbe = ' ' + a.zustand; }
  else text = jetzt ? jetzt.text : a.detail;
  const z = el('kompakt', null, ring(a, 18), el('haupt t fett' + farbe, text));
  if (a.zustand === 'arbeitet') z.append(a.schritte.length ? el('zahl grau', erledigt(a) + '/' + a.schritte.length) : uhr(a, 'zahl grau'));
  if (alle.length > 1) z.append(el('plus' + (!a.ungelesen && alle.some(x => x.ungelesen) ? ' gruen' : ''), '+' + (alle.length - 1)));
  return z;
}

function liste(alle) {
  const s = el('liste');
  alle.slice(0, 5).forEach((a, i) => s.append(zeile(a, i === 0 || a.schritte.length > 0 && alle.length <= 2)));
  if (alle.length > 5) s.append(el('weitere grau', 'und ' + (alle.length - 5) + ' weitere'));
  return s;
}

function zeile(a, gross) {
  const laeuft = a.zustand === 'arbeitet', unten = laeuft ? a.detail : a.zustand === 'fertig' && a.hintergrund > 0 ? 'Fertig, im Hintergrund läuft noch etwas' : a.kopf;
  const z = el('zeile', null, ring(a, 24), el('oben', null, el('titel t fett', a.titel), uhr(a, 'uhr grau')), el('t ' + (laeuft ? 'grau' : 'fett ' + a.zustand), unten));
  const antwort = antworten(a); if (antwort) z.append(antwort); else if (!laeuft && a.detail) z.append(zeilen('grau', a.detail, 2));
  if (a.schritte.length) {
    const b = el('balken' + (a.zustand === 'fertig' ? ' gruen' : '') + (laeuft ? ' lebt' : ''));
    for (const s of a.schritte) { const i = document.createElement('i'); i.className = s.status; b.append(i); }
    z.append(b); if (gross && a.zustand !== 'fertig') z.append(schritte(a));
  }
  return klick(z, () => window.bruecke.tu('oeffne', a.id));
}

function schritte(a) {
  // Bei langen Listen das Stück rund um den aktuellen Schritt zeigen
  const jetzt = Math.max(0, a.schritte.findIndex(x => x.status === 'in_progress')), von = Math.max(0, Math.min(jetzt - 2, a.schritte.length - 7)), s = el('schritte');
  for (const x of a.schritte.slice(von, von + 7)) {
    const dran = x.status === 'in_progress', art = x.status === 'completed' ? svg('path', { d: 'M2.5 7 L5.5 10 L11 3.8', fill: 'none', stroke: 'var(--blau)', 'stroke-width': 1.8, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }) : svg('circle', { cx: 6.5, cy: 6.5, r: dran ? 3.5 : 2.9, fill: dran ? 'var(--blau)' : 'none', stroke: dran ? 'none' : 'var(--grau)', 'stroke-width': 1.2 });
    s.append(el('schritt', null, svg('svg', { width: 13, height: 13 }, [art]), el('t ' + (dran ? 'fett' : 'grau'), x.text)));
  }
  return s;
}

// Knöpfe für die offene Rückfrage dieser Sitzung, sonst null
function antworten(a) {
  const f = a.anfrage; if (!f) return null;
  const s = el('antwort'), sende = (ja, wahl) => window.bruecke.tu('antworte', { nr: f.nr, ja, wahl });
  if (f.optionen.length) {
    s.append(zeilen('frage', f.text, 6));
    f.optionen.forEach((o, i) => { const n = document.createElement('b'); n.textContent = i + 1; s.append(klick(el('option knopf', null, n, el('', null, el('t fett', o.text), o.erklaerung && el('t grau', o.erklaerung))), () => sende(true, o.text))); });
    return s;
  }
  s.append(zeilen('code', f.text, 12));
  if (!f.ja) s.append(el('grau', 'Zu lang für die Island. Sieh es dir vor einem Ja in Claude an.'));
  const k = el('knoepfe'); if (f.ja) k.append(klick(el('knopf', 'Ja'), () => sende(true)));
  k.append(klick(el('knopf', 'Nein'), () => sende(false))); if (!f.ja) k.append(klick(el('knopf', 'In Claude ansehen'), () => window.bruecke.tu('oeffne', a.id)));
  s.append(k); return s;
}

function meldung(m, neu) {
  const a = m.a, z = a ? a.zustand : 'arbeitet', antwort = a && antworten(a);
  const reihe = el('reihe', null, punkt(z, 34, 'gross' + (neu && a ? ' neu' : '') + (z === 'fertig' ? '' : ' dreimal')), el('text', null, el('kopf t fett ' + (a ? z : ''), m.kopf), a && el('titel t fett', a.titel), !antwort && m.text && zeilen('grau', m.text, a ? 3 : 5)));
  if (a) reihe.append(klick(el('oeffnen knopf', 'Öffnen'), () => window.bruecke.tu('oeffne', a.id)));
  const g = el('meldung', null, reihe, antwort);
  if (m.knoepfe) g.append(el('knoepfe', null, ...m.knoepfe.map((t, i) => klick(el('knopf', t), () => window.bruecke.tu('knopf', i)))));
  return a ? klick(g, () => window.bruecke.tu('oeffne', a.id)) : g;
}

// ---------- Bewegung: eine Feder für alles ----------
const feder = () => ({ wert: 0, ziel: 0, tempo: 0 }), b = feder(), h = feder(), r = feder(), y = feder(), o = { wert: 0, ziel: 0 };
let daempf = .8, laeuft = false, zuletzt = 0, stupser = [];
const setze = (f, v) => { f.wert = f.ziel = v; f.tempo = 0; };
const schritt = (f, dt, kraft, d) => { f.tempo += (kraft * (f.ziel - f.wert) - 2 * d * Math.sqrt(kraft) * f.tempo) * dt; f.wert += f.tempo * dt; };
const ruht = f => Math.abs(f.ziel - f.wert) < .12 && Math.abs(f.tempo) < 2.5;
function ziel(w, hh, rr, yy, oo, d) {
  b.ziel = w; h.ziel = hh; r.ziel = rr; y.ziel = yy; o.ziel = oo; daempf = d;
  if (ruhig.matches) { [b, h, r, y].forEach(f => setze(f, f.ziel)); o.wert = oo; }
  if (!laeuft) { laeuft = true; zuletzt = 0; requestAnimationFrame(bild); }
}
function bild(t) {
  const dt = Math.min(zuletzt ? (t - zuletzt) / 1000 : 1 / 60, .05); zuletzt = t;
  stupser = stupser.filter(s => { if (Date.now() < s) return true; b.tempo += 330; h.tempo += 120; return false; });
  for (let i = 0; i < 8; i++) { const d = dt / 8; schritt(b, d, 300, daempf); schritt(h, d, 300, Math.max(.72, daempf)); schritt(r, d, 300, 1); schritt(y, d, 260, .85); }
  o.wert += (o.ziel - o.wert) * (1 - Math.exp(-dt * (o.ziel === 0 ? 11 : 16)));
  let still = [b, h, r, y].every(ruht) && Math.abs(o.wert - o.ziel) < .01 && !stupser.length;
  if (o.ziel === 0 && o.wert < .02) still = true;
  if (still) { [b, h, r, y].forEach(f => setze(f, f.ziel)); o.wert = o.ziel; }
  male();
  if (!still) { requestAnimationFrame(bild); return; }
  laeuft = false; if (stand.modus === 'weg') { halter.replaceChildren(); window.bruecke.tu('versteckt'); }
}
function male() {
  const w = Math.min(BREITE, Math.max(20, b.wert)), hh = Math.max(20, h.wert), rr = Math.max(1, Math.min(r.wert, w / 2, hh / 2)), x = (BREITE - w) / 2, oben = RAND + y.wert, d = Math.max(0, Math.min(1, o.wert));
  Object.assign(insel.style, { left: x + 'px', top: oben + 'px', width: w + 'px', height: hh + 'px', borderRadius: rr + 'px', opacity: d });
  window.bruecke.form([x, oben, w, hh, rr, d]);
}

// ---------- Anzeige ----------
function licht(art, z) { for (const e of [leuchte, schimmer]) { e.className = ''; void e.offsetWidth; e.style.setProperty('--f', FARBE[z] || 'transparent'); e.className = art; } stupser = []; }

function zeige(s) {
  const war = stand.modus; stand = s; uhren = []; document.body.classList.toggle('glas', s.glas);
  if (s.modus === 'weg') { licht('', ''); ziel(34, 34, 17, -46, 0, .95); return; }
  if (war === 'weg' && o.wert < .05) { setze(b, 34); setze(h, 34); setze(r, 17); setze(y, -34); o.wert = 0; }
  const neu = s.modus === 'meldung' && s.meldung.nr !== letzteMeldung; if (neu) letzteMeldung = s.meldung.nr;
  const inhalt = s.modus === 'kompakt' ? kompakt(s.aufgaben) : s.modus === 'liste' ? liste(s.aufgaben) : meldung(s.meldung, neu), wechsel = war !== s.modus || neu;
  for (const alt of [...halter.children]) if (!wechsel || alt.classList.contains('raus')) alt.remove(); else { alt.classList.add('raus'); setTimeout(() => alt.remove(), 140); }
  if (wechsel) inhalt.classList.add('rein');
  halter.append(inhalt); const w = Math.ceil(inhalt.offsetWidth), hh = Math.ceil(inhalt.offsetHeight), z = s.modus === 'meldung' && s.meldung.a ? s.meldung.a.zustand : 'arbeitet';
  ziel(w, hh, s.modus === 'kompakt' ? hh / 2 : 26, 0, 1, z === 'fertig' ? .62 : hh > h.ziel ? .74 : .86);
  if (neu && z !== 'arbeitet') { licht(z === 'fertig' ? 'fertig' : 'braucht', z); if (z !== 'fertig' && !ruhig.matches) stupser = z === 'wartet' ? [Date.now() + 480, Date.now() + 690] : [Date.now() + 480]; }
  else if (s.modus === 'kompakt' && s.aufgaben[0].zustand === 'wartet') { if (leuchte.className !== 'dauer') licht('dauer', 'wartet'); }
  else if (s.modus !== 'meldung' || z === 'arbeitet') licht('', '');
}
window.bruecke.empfange(s => { if (s.ton) klang(s.ton); else zeige(s); });
setInterval(() => uhren.forEach(f => f()), 1000);

// ---------- Maus ----------
// Das Fenster hat nie den Fokus, deshalb kommt die Mausposition vom Hauptprogramm statt über :hover
let drauf = null, gezogen = false, griff = null;
window.bruecke.maus(p => {
  const e = p && document.elementFromPoint(p.x, p.y), k = e && e.closest('.klick');
  if (k !== drauf) { if (drauf) drauf.classList.remove('drauf'); if (k) k.classList.add('drauf'); drauf = k; }
});
addEventListener('mousedown', e => { if (e.button) return; gezogen = false; griff = e.screenX; window.bruecke.tu('griff'); });
addEventListener('mousemove', e => { if (griff !== null && Math.abs(e.screenX - griff) > 6) gezogen = true; });
addEventListener('mouseup', e => { if (griff !== null && Math.abs(e.screenX - griff) > 6) gezogen = true; griff = null; window.bruecke.tu('los'); });
addEventListener('error', e => window.bruecke.tu('fehler', e.message + ' ' + e.filename + ':' + e.lineno));

// ---------- Klang ----------
let audio;
function klang(art) {
  try {
    audio = audio || new AudioContext(); audio.resume(); const [toene, abstand] = art === 'fertig' ? [[659.3, 987.8], .11] : [[880, 1174.7, 880], .13];
    toene.forEach((f, i) => { for (const [mal, laut] of [[1, .2], [2, .05]]) { const t = audio.currentTime + .03 + i * abstand, o = audio.createOscillator(), g = audio.createGain(); o.frequency.value = f * mal; g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(laut, t + .005); g.gain.exponentialRampToValueAtTime(.0005, t + .7); o.connect(g).connect(audio.destination); o.start(t); o.stop(t + .75); } });
  } catch { }
}
window.bruecke.tu('bereit');
