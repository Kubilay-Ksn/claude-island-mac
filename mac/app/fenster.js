'use strict';
// Zeichnet die Pille. Alle Texte kommen aus Chats und werden nur als Text eingesetzt, nie als HTML.
const BREITE = 460, RAND = 8, $ = id => document.getElementById(id);
const insel = $('insel'), halter = $('halter'), leuchte = $('leuchte'), schimmer = $('schimmer'), kerbe = $('kerbe');
const FARBE = { wartet: 'var(--orange)', fertig: 'var(--gruen)', fehler: 'var(--rot)', arbeitet: 'var(--blau)' };
const ruhig = matchMedia('(prefers-reduced-motion: reduce)');
let stand = { modus: 'weg' }, uhren = [], letzteMeldung = 0;

function el(klasse, text, ...kinder) { const e = document.createElement('div'); e.className = klasse; if (text != null) e.textContent = text; e.append(...kinder.filter(Boolean)); return e; }
function zeilen(klasse, text, n) { const e = el(klasse + ' t mehr', text); e.style.setProperty('--n', n); return e; }
function klick(e, f) { e.classList.add('klick'); e.addEventListener('click', x => { x.stopPropagation(); if (!gezogen) f(); }); return e; }
function svg(art, w, kinder) { const e = document.createElementNS('http://www.w3.org/2000/svg', art); for (const k in w) e.setAttribute(k, w[k]); e.append(...(kinder || [])); return e; }
const S = (deutsch, english) => stand.en ? english : deutsch;
function dauer(ms) { const s = Math.floor(ms / 1000), m = Math.floor(s / 60); return s < 60 ? Math.max(1, s) + S(' Sek', ' sec') : m < 60 ? m + S(' Min', ' min') : Math.floor(m / 60) + S(' Std ', ' h ') + m % 60 + S(' Min', ' min'); }
function uhr(a, klasse) { const e = el(klasse), f = () => { const d = dauer(Date.now() - (a.ungelesen ? a.ende : a.beginn)); e.textContent = a.ungelesen ? S('vor ' + d, d + ' ago') : d; }; f(); uhren.push(f); return e; }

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
  else if (a.ungelesen) { text = (a.zustand === 'fehler' ? S('Hängt: ', 'Stuck: ') : S('Fertig: ', 'Done: ')) + a.titel; farbe = ' ' + a.zustand; }
  else text = jetzt ? jetzt.text : a.detail;
  const z = el('kompakt', null, ring(a, 18), el('haupt t fett' + farbe, text));
  if (a.zustand === 'arbeitet') z.append(a.schritte.length ? el('zahl grau', erledigt(a) + '/' + a.schritte.length) : uhr(a, 'zahl grau'));
  if (stand.limit) z.append(limitring(15));
  if (alle.length > 1) z.append(el('plus' + (!a.ungelesen && alle.some(x => x.ungelesen) ? ' gruen' : ''), '+' + (alle.length - 1)));
  return z;
}

function liste(alle) {
  const s = el('liste');
  alle.slice(0, 5).forEach((a, i) => s.append(zeile(a, i === 0 || a.schritte.length > 0 && alle.length <= 2)));
  if (alle.length > 5) s.append(el('weitere grau', S('und ', 'and ') + (alle.length - 5) + S(' weitere', ' more')));
  if (stand.limit) s.append(el('limit grau', null, limitring(15), el('t', stand.limit.text)));
  return s;
}

function zeile(a, gross) {
  const laeuft = a.zustand === 'arbeitet', unten = laeuft ? a.detail : a.zustand === 'fertig' && a.hintergrund > 0 ? S('Fertig, im Hintergrund läuft noch etwas', 'Done, something is still running in the background') : a.kopf;
  const z = el('zeile', null, ring(a, 24), el('oben', null, el('titel t fett', a.titel), uhr(a, 'uhr grau')), el('t ' + (laeuft ? 'grau' : 'fett ' + a.zustand), unten));
  const antwort = antworten(a); if (antwort) z.append(antwort); else if (!laeuft && a.detail) { const zwei = stand.kurz && a.zustand === 'fertig' && a.kurz; z.append(zeilen('grau', zwei ? a.kurz : a.detail, zwei ? 6 : 2)); }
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
  if (!f.ja) s.append(el('grau', S('Zu lang für die Island. Sieh es dir vor einem Ja in Claude an.', 'Too long for the Island. Check it in Claude before you say yes.')));
  const k = el('knoepfe'); if (f.ja) k.append(klick(el('knopf', S('Ja', 'Yes')), () => sende(true)));
  k.append(klick(el('knopf', S('Nein', 'No')), () => sende(false))); if (!f.ja) k.append(klick(el('knopf', S('In Claude ansehen', 'View in Claude')), () => window.bruecke.tu('oeffne', a.id)));
  s.append(k); return s;
}

function meldung(m, neu) {
  const a = m.a, z = a ? a.zustand : m.zeichen || 'arbeitet', antwort = a && antworten(a);
  const reihe = el('reihe', null, punkt(z, 34, 'gross' + (neu && a ? ' neu' : '') + (z === 'fertig' ? '' : ' dreimal')), el('text', null, el('kopf t fett ' + (a ? z : ''), m.kopf), a && el('titel t fett', a.titel), !antwort && m.text && zeilen('grau', m.text, a ? 3 : 7)));
  if (a) reihe.append(klick(el('oeffnen knopf', S('Öffnen', 'Open')), () => window.bruecke.tu('oeffne', a.id)));
  const g = el('meldung', null, reihe, antwort);
  if (m.knoepfe) g.append(el('knoepfe', null, ...m.knoepfe.map((t, i) => klick(el('knopf', t), () => window.bruecke.tu('knopf', i)))));
  return a ? klick(g, () => window.bruecke.tu('oeffne', a.id)) : g;
}

// Kleiner Ring: wie viel vom Claude-Limit weg ist
function limitring(d) {
  const p = stand.limit.prozent, m = d / 2, w = { cx: m, cy: m, r: (d - 2.6) / 2, fill: 'none', 'stroke-width': 2.6 };
  return svg('svg', { class: 'ring voll', width: d, height: d }, [svg('circle', { ...w, stroke: 'var(--spur)' }), ...(p > 0 ? [svg('circle', { ...w, stroke: `var(--${p >= 90 ? 'rot' : p >= 70 ? 'orange' : 'gruen'})`, 'stroke-linecap': 'round', pathLength: 1, 'stroke-dasharray': Math.max(.03, Math.min(.999, p / 100)) + ' 1', transform: `rotate(-90 ${m} ${m})` })] : [])]);
}

// ---------- Eigenes Menü ----------
const tat = t => () => window.bruecke.tu('menue', t), strich = d => svg('svg', { width: 10, height: 10 }, [svg('path', { d, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.7, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' })]);
const schalter = ([t, name, text, an]) => klick(el('schalter', null, el('text', null, el('t fett', name), el('t grau klein', text)), el('bahn' + (an ? ' an' : ''), null, el('knauf'))), tat(t));
const taste = (text, t, extra) => klick(el('knopf t fett ' + (extra || ''), text), tat(t));
function karte(nr, name, text, t) {
  const probe = el('probe p' + nr); if (nr === 2) probe.append(svg('svg', { width: 74, height: 14 }, [svg('path', { d: kerbenform(12, 62, 12, 6, 5, 5, false, false, 5), fill: '#000', stroke: 'rgba(255,255,255,.4)', 'stroke-width': .8 })]));
  return klick(el('knopf karte' + (stand.menue.stil === nr ? ' an' : ''), null, probe, el('t fett', name), el('t grau klein', text)), tat(t));
}
function menue(m) {
  if (m.mehr) return el('menue', null,
    el('titelzeile', null, klick(el('rund', null, strich('M7 1 L3 5 L7 9')), tat('zurueck')), el('t fett', S('Mehr', 'More'))),
    el('wahl', null, taste('Deutsch', 'deutsch', stand.en ? '' : 'an'), taste('English', 'english', stand.en ? 'an' : '')),
    schalter(['tropfen', S('Tropfen-Sound', 'Droplet sound'), m.ton ? S('Beim Starten und Beenden der Island', 'When the Island starts and quits') : S('Gerade still, weil der Ton aus ist', 'Silent right now because sound is off'), m.tropfen]),
    m.tropfen && el('wahl', null, ...[['tief', S('Tief', 'Deep')], ['hell', S('Hell', 'Bright')], ['wasser', S('Wasser', 'Water')]].map(([k, name]) => taste(name, 'klang-' + k, m.klang === k ? 'an' : ''))),
    schalter(['hook', S('Antworten per Knopf', 'Answer by button'), S('Claudes Rückfragen direkt in der Island beantworten', 'Answer Claude\'s questions right in the Island'), m.hook]),
    schalter(['mitclaude', S('Mit Claude starten', 'Start with Claude'), S('Geht mit Claude auf und zu, App oder Terminal', 'Opens and closes with Claude, app or terminal'), m.autostart === 'claude']),
    schalter(['autostart', S('Beim Anmelden starten', 'Start at login'), S('Nach jedem Neustart von selbst da', 'There after every restart'), m.autostart === 'anmelden']),
    m.updates !== null && schalter(['updates', S('Nach Updates sehen', 'Check for updates'), S('Einmal am Tag, du entscheidest per Klick. Jetzt: ', 'Once a day, you decide with a click. Now: ') + m.nummer, m.updates]),
    taste(S('Fertiges ausblenden', 'Clear finished tasks'), 'fertiges', 'breit'), taste(S('In die Mitte setzen', 'Move to the center'), 'mitte', 'breit'), taste(S('Claude Island beenden', 'Quit Claude Island'), 'beenden', 'breit fehler'));
  return el('menue', null,
    el('titelzeile', null, el('t fett', S('Stil der Island', 'Island style')), klick(el('rund zu', null, strich('M1 1 L9 9 M9 1 L1 9')), tat('zu'))),
    el('wahl', null, karte(0, 'Liquid Glass', S('Milchig, weich', 'Frosted, soft'), 'liquid'), karte(1, 'Prism Wrap', S('Klar, bricht Licht', 'Clear, bends light'), 'prisma'), karte(2, 'Notch', S('Schwarz, am Rand', 'Black, on the edge'), 'notch')),
    ...m.schalter.map(schalter), m.update && taste('Update auf '.replace('auf', S('auf', 'to')) + m.update, 'update', 'breit mittig'),
    el('knoepfe', null, taste(m.ton ? S('Ton: an', 'Sound: on') : S('Ton: aus', 'Sound: off'), 'ton'), taste(m.pause ? S('Meldungen: aus', 'Alerts: off') : S('Meldungen: an', 'Alerts: on'), 'pause'), m.heute && taste(S('Heute', 'Today'), 'heute'), taste(S('Mehr …', 'More …'), 'mehr')));
}

// ---------- Schnellauftrag ----------
const feld = document.createElement('textarea'); feld.maxLength = 600; feld.rows = 1; feld.spellcheck = false;
const wachse = () => { feld.style.height = 'auto'; feld.style.height = Math.min(110, feld.scrollHeight) + 'px'; };
feld.addEventListener('input', () => { wachse(); if (stand.modus === 'eingabe') passeAn(halter.lastElementChild, .86); });
feld.addEventListener('keydown', e => { if (e.isComposing) return; if (e.key === 'Escape') { e.preventDefault(); window.bruecke.tu('abbruch'); } else if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); window.bruecke.tu('schicke', feld.value); } });
window.bruecke.leer(() => { feld.value = ''; });
function eingabe() { setTimeout(() => { wachse(); feld.focus(); }, 30); return el('eingabe', null, el('fett', S('Was soll Claude tun?', 'What should Claude do?')), feld, el('grau klein', S('Enter öffnet Claude mit deinem Satz, Esc bricht ab', 'Enter opens Claude with your text, Esc cancels'))); }

// ---------- Notch ----------
// Schwarz, ohne Spalt am oberen Rand, mit weichen Übergängen. l, r: Breite der Bögen oben.  links, rechts: hängt am Seitenrand, dann läuft der Bogen unten dort aus
function kerbenform(x0, x1, unten, rund, l, r, links, rechts, weit) {
  const c = .42; return `M${x0 - l} 0C${x0 - l * (1 - .58)} 0 ${x0} ${l * c} ${x0} ${l}`
    + (links ? `L${x0} ${unten + weit}C${x0} ${unten + weit * c} ${x0 + weit * c} ${unten} ${x0 + weit} ${unten}` : `L${x0} ${unten - rund}C${x0} ${unten - rund * c} ${x0 + rund * c} ${unten} ${x0 + rund} ${unten}`)
    + (rechts ? `L${x1 - weit} ${unten}C${x1 - weit * c} ${unten} ${x1} ${unten + weit * c} ${x1} ${unten + weit}` : `L${x1 - rund} ${unten}C${x1 - rund * c} ${unten} ${x1} ${unten - rund * c} ${x1} ${unten - rund}`)
    + `L${x1} ${r}C${x1} ${r * c} ${x1 + r * c} 0 ${x1 + r} 0Z`;
}
let ort = { m: BREITE / 2, l: false, r: false, oben: 0 };
const zieht = luft => luft >= 36 ? luft : Math.max(0, (luft - 18) * 2);      // nahe der Ecke rastet die Notch am Seitenrand ein
function pilleLinks(w) {
  const x = ort.m - w / 2, frei = BREITE - w; if (stand.stil !== 2) return Math.max(RAND, Math.min(frei - RAND, x));
  const y = Math.max(0, Math.min(frei, x)); return ort.l ? zieht(y) : ort.r ? frei - zieht(frei - y) : y;
}
window.bruecke.ort(o => { const hoch = o.oben !== ort.oben; ort = o; if (hoch && stand.modus !== 'weg') zeige(stand); else if (hoch) ruhe(); else if (!laeuft) male(); });
// Läuft nichts, bleibt die Notch klein und leer stehen. Über der echten Kamera-Aussparung verschmilzt sie mit ihr
function ruhe() { ziel(ort.oben ? 210 : 118, ort.oben || 20, 10, 0, 1, .9); }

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
  laeuft = false; if (stand.modus === 'weg' && stand.stil !== 2) { halter.replaceChildren(); window.bruecke.tu('versteckt'); }
}
function male() {
  const w = Math.min(BREITE, Math.max(20, b.wert)), hh = Math.max(20, h.wert), d = Math.max(0, Math.min(1, o.wert)), x = pilleLinks(w), notch = stand.stil === 2, oben = (notch ? 0 : RAND) + y.wert; let rr = Math.max(1, Math.min(r.wert, w / 2, hh / 2)), ecken = rr + 'px';
  if (notch) {
    const unten = Math.max(0, oben + hh), weit = Math.min(13, unten * .45), links = ort.l && x < .5, rechts = ort.r && BREITE - w - x < .5; rr = Math.max(1, Math.min(rr, unten - weit));
    kerbe.firstChild.setAttribute('d', unten < 3 ? '' : kerbenform(x, x + w, unten, rr, links ? 0 : Math.min(weit, x), rechts ? 0 : Math.min(weit, BREITE - w - x), links, rechts, weit)); kerbe.style.opacity = d; ecken = `0 0 ${rechts ? 0 : rr}px ${links ? 0 : rr}px`;
  }
  Object.assign(insel.style, { left: x + 'px', top: oben + 'px', width: w + 'px', height: hh + 'px', borderRadius: ecken, opacity: d });
  window.bruecke.form([x, oben, w, hh, rr, d]);
}

// ---------- Anzeige ----------
function licht(art, z) { for (const e of [leuchte, schimmer]) { e.className = ''; void e.offsetWidth; e.style.setProperty('--f', FARBE[z] || 'transparent'); e.className = art; } stupser = []; }

// Die Glastropfen vom Start haben eben genau diese Pille geformt
function nahtlos(p) { setze(b, p.b); setze(h, p.h); setze(r, p.h / 2); setze(y, 0); o.wert = 1; }
function passeAn(inhalt, d) { const w = Math.ceil(inhalt.offsetWidth), hh = Math.ceil(inhalt.offsetHeight) + (stand.stil === 2 ? ort.oben : 0); ziel(w, hh, stand.modus === 'kompakt' ? Math.min(17, hh / 2) : 26, 0, 1, d); }
function zeige(s) {
  const war = stand.modus; stand = s; uhren = []; ort = s.ort; document.body.className = (s.glas ? 'glas ' : '') + ['liquid', 'prisma', 'notch'][s.stil]; halter.style.top = (s.stil === 2 ? ort.oben : 0) + 'px'; document.documentElement.lang = s.en ? 'en' : 'de';
  if (s.modus === 'weg' && s.stil === 2) { licht('', ''); halter.replaceChildren(); if (o.wert < .05) { setze(b, 34); setze(h, 34); setze(r, 17); setze(y, -34); } if (s.nahtlos) nahtlos(s.nahtlos); ruhe(); return; }
  if (s.modus === 'weg') { licht('', ''); ziel(34, 34, 17, -46, 0, .95); return; }
  if (war === 'weg' && o.wert < .05) { setze(b, 34); setze(h, 34); setze(r, 17); setze(y, -34); o.wert = 0; }
  if (s.nahtlos) nahtlos(s.nahtlos);
  const neu = s.modus === 'meldung' && s.meldung.nr !== letzteMeldung; if (neu) letzteMeldung = s.meldung.nr;
  const inhalt = s.modus === 'menue' ? menue(s.menue) : s.modus === 'eingabe' ? eingabe() : s.modus === 'kompakt' ? kompakt(s.aufgaben) : s.modus === 'liste' ? liste(s.aufgaben) : meldung(s.meldung, neu), wechsel = war !== s.modus || neu;
  for (const alt of [...halter.children]) if (!wechsel || alt.classList.contains('raus')) alt.remove(); else { alt.classList.add('raus'); setTimeout(() => alt.remove(), 140); }
  if (wechsel) inhalt.classList.add('rein');
  halter.append(inhalt); const z = s.modus === 'meldung' && s.meldung.a ? s.meldung.a.zustand : 'arbeitet';
  passeAn(inhalt, z === 'fertig' ? .62 : inhalt.offsetHeight > h.ziel ? .74 : .86);
  if (neu && z !== 'arbeitet') { licht(z === 'fertig' ? 'fertig' : 'braucht', z); if (z !== 'fertig' && !ruhig.matches) stupser = z === 'wartet' ? [Date.now() + 480, Date.now() + 690] : [Date.now() + 480]; }
  else if (s.modus === 'kompakt' && s.aufgaben[0].zustand === 'wartet') { if (leuchte.className !== 'dauer') licht('dauer', 'wartet'); }
  else if (s.modus !== 'meldung' || z === 'arbeitet') licht('', '');
}
window.bruecke.empfange(zeige);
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
addEventListener('contextmenu', e => { e.preventDefault(); window.bruecke.tu('rechts'); });
addEventListener('error', e => window.bruecke.tu('fehler', e.message + ' ' + e.filename + ':' + e.lineno));
window.bruecke.tu('bereit');
