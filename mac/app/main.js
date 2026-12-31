'use strict';
const { app, BrowserWindow, Tray, Menu, nativeImage, screen, ipcMain, powerMonitor } = require('electron');
const fs = require('fs'), path = require('path'), os = require('os');
const { Beobachter } = require('./daten'), { Annahme, Eintrag } = require('./antwort'), { Umgebung, Autostart, programm } = require('./umgebung'), { spiele } = require('./ton');

const MAC = process.platform === 'darwin', BREITE = 460, HOEHE = 600, RAND = 8;
const heim = os.homedir(), ordner = path.join(heim, '.claude-island');
const claude = process.env.CLAUDE_CONFIG_DIR || path.join(heim, '.claude'), einstellungen = path.join(claude, 'settings.json');
fs.mkdirSync(ordner, { recursive: true, mode: 0o700 }); try { fs.chmodSync(ordner, 0o700); } catch { }
const configPfad = path.join(ordner, 'einstellungen.json'), logPfad = path.join(ordner, 'log.txt');
let config = { ton: true, lage: .5, gefragt: 0 }; try { config = { ...config, ...JSON.parse(fs.readFileSync(configPfad, 'utf8')) }; } catch { }
if (!(config.lage >= 0 && config.lage <= 1)) config.lage = .5;
const speichere = () => { try { fs.writeFileSync(configPfad, JSON.stringify(config)); } catch { } };
// Nur Technisches, nie Inhalte aus Chats
const notiz = t => { try { if (fs.existsSync(logPfad) && fs.statSync(logPfad).size > 2e5) fs.unlinkSync(logPfad); fs.appendFileSync(logPfad, new Date().toISOString() + ' ' + t + '\n', { mode: 0o600 }); } catch { } };
process.on('uncaughtException', e => notiz('FEHLER ' + (e && e.stack)));
process.on('unhandledRejection', e => notiz('FEHLER ' + (e && e.stack || e)));

let fenster, tray, glas = null, modul = null, beobachter, annahme, bereit = false;
const umgebung = new Umgebung();
let aufgaben = [], vorher = new Map(), schlange = [], meldung = null, meldungBis = 0, meldungNr = 0, pause = false;
let modus = 'weg', signatur = '', drueber = false, seitWechsel = 0, gezeigtSeit = 0, ignoriert = null, form = null, letzteMaus = '', zug = null;
const beantwortet = new Map();

// ---------- Glas ----------
// Stürzt das Glas ab, bleibt der Merker liegen und der nächste Start läuft ohne Glas (dunkel getönt)
function ladeGlas() {
  if (!MAC) return;
  const merker = path.join(ordner, 'glas-versuch-' + app.getVersion());
  if (fs.existsSync(merker)) { notiz('GLAS aus, letzter Start ist dabei abgebrochen'); return; }
  try {
    fs.writeFileSync(merker, '');
    modul = require(path.join(process.resourcesPath, 'glas.node'));
    if (modul.an(fenster.getNativeWindowHandle())) glas = modul;
    setTimeout(() => { try { fs.unlinkSync(merker); } catch { } }, 6000);
  } catch (e) { notiz('GLAS ' + e.message); try { fs.unlinkSync(merker); } catch { } }
  notiz('GLAS ' + !!glas);
}

const ton = art => { try { notiz('TON ' + art + ' ' + spiele(art, ordner, modul)); } catch (e) { notiz('TON ' + e.message); } };

// ---------- Texte ----------
function dauer(ms) {
  const s = Math.floor(ms / 1000); if (s < 60) return Math.max(1, s) + ' Sek';
  const m = Math.floor(s / 60); return m < 60 ? m + ' Min' : Math.floor(m / 60) + ' Std ' + m % 60 + ' Min';
}
function kopf(a) {
  if (a.zustand === 'wartet') return a.warteArt;
  if (a.zustand === 'fehler') return 'Claude ist hängen geblieben';
  return a.frage ? 'Fertig, mit einer Frage' : 'Fertig nach ' + dauer(a.ende - a.beginn);
}

// ---------- Ablauf ----------
let runden = 0;
function takt() {
  if (runden++ % 3 === 0 && (aufgaben.length || meldung)) umgebung.schaue();
  try { neu(beobachter.runde()); } catch (e) { notiz('RUNDE ' + e.stack); }
}

function neu(liste) {
  for (const a of liste) {
    if (!a.hostId) umgebung.heimat(a.pid);
    const am = beantwortet.get(a.id);
    if (am) { if (Date.now() - am > 3000) beantwortet.delete(a.id); else if (a.zustand === 'wartet') alsBeantwortet(a); }
    if (a.einmalig || a.zustand === 'wartet' && vorher.get(a.id) !== 'wartet') melde(a);
  }
  const rang = a => a.zustand === 'wartet' ? 0 : a.ungelesen ? 2 : 1;
  aufgaben = liste.filter(a => !a.einmalig).sort((x, y) => rang(x) - rang(y) || y.beginn - x.beginn);
  vorher = new Map(aufgaben.map(a => [a.id, a.zustand]));
  // In Claude selbst beantwortet oder Sitzung unbekannt: den wartenden Hook freigeben
  for (const f of [...annahme.offen]) if (Date.now() - f.seit > 4000 && vorher.get(f.sitzung) !== 'wartet') annahme.verwerfe(f);
  if (meldung && ueberholt(meldung)) meldung = null;
  if (meldung && meldung.a && !meldung.a.einmalig) { const j = aufgaben.find(a => a.id === meldung.a.id); if (j) { meldung.a = j; meldung.text = j.detail || meldung.text; meldung.kopf = kopf(j); } }
  aktualisiere();
}

function ueberholt(m) {
  if (!m.a) return false;
  const z = vorher.get(m.a.id);
  return m.a.einmalig ? !z || z === 'arbeitet' || z === 'wartet' : z !== m.a.zustand;
}

function melde(a) {
  if (pause || umgebung.vorne(a)) return;
  schlange.push({ nr: ++meldungNr, a, kopf: kopf(a), text: a.detail, dauer: a.zustand === 'fertig' ? 7 : 10 });
  if (config.ton) ton(a.zustand === 'fertig' ? 'fertig' : 'braucht');
}
const hinweis = (k, t) => schlange.push({ nr: ++meldungNr, kopf: k, text: t, dauer: 6 });

// Einmal beim ersten Start fragen, statt ungefragt etwas einzutragen
function frageErstes() {
  if (config.gefragt < 1 && !Eintrag.an(einstellungen)) { schlange.push({ nr: ++meldungNr, kopf: 'Direkt hier antworten?', text: 'Dann kannst du Claudes Rückfragen mit einem Klick in der Island beantworten. Dafür kommt ein Eintrag (Hook) in deine Claude-Einstellungen. Abschalten geht jederzeit im Menü.', dauer: 1e6, wahl: 'hook', knoepfe: ['Einschalten', 'Nein danke'] }); return; }
  if (config.gefragt < 2 && MAC && !Autostart.an()) { schlange.push({ nr: ++meldungNr, kopf: 'Beim Anmelden starten?', text: 'Dann ist die Island nach jedem Neustart von selbst da.', dauer: 1e6, wahl: 'autostart', knoepfe: ['Ja, gern', 'Nein danke'] }); return; }
}

function aktualisiere() {
  if (!bereit) return;
  const jetzt = Date.now(), seit = jetzt - seitWechsel;
  const offen = drueber && seit > 90 || !drueber && modus === 'liste' && seit < 280;
  if (meldung && drueber) meldungBis = Math.max(meldungBis, jetzt + 2500);
  if (meldung && jetzt > meldungBis) meldung = null;
  // Eine offene Einrichtungsfrage macht Platz, wenn Claude etwas meldet, und kommt danach wieder
  if (meldung && meldung.wahl && schlange.some(m => m.a)) { schlange.push(meldung); meldung = null; }
  if (!meldung) schlange.sort((x, y) => (y.a ? 1 : 0) - (x.a ? 1 : 0));
  while (!meldung && schlange.length) { const m = schlange.shift(); if (ueberholt(m)) continue; meldung = m; meldungBis = jetzt + m.dauer * 1000; }
  const ziel = meldung ? 'meldung' : !aufgaben.length ? 'weg' : offen ? 'liste' : 'kompakt';
  const mitFrage = a => { const f = a.zustand === 'wartet' ? annahme.fuer(a.id) : null; return { ...a, kopf: kopf(a), anfrage: f && { nr: f.nr, text: f.text, optionen: f.optionen, ja: f.ja } }; };
  const bild = { modus: ziel, glas: !!glas };
  if (ziel === 'meldung') bild.meldung = { nr: meldung.nr, kopf: meldung.kopf, text: meldung.text, knoepfe: meldung.knoepfe, a: meldung.a && mitFrage(meldung.a) };
  else if (ziel !== 'weg') bild.aufgaben = aufgaben.map(mitFrage);
  const sig = JSON.stringify(bild, (k, v) => k === 'ende' || k === 'pid' ? undefined : v);
  if (sig === signatur) return;
  signatur = sig; modus = ziel; gezeigtSeit = jetzt;
  if (ziel !== 'weg' && !fenster.isVisible()) { platziere(); fenster.showInactive(); fenster.setAlwaysOnTop(true, 'screen-saver'); }
  fenster.webContents.send('stand', bild);
}

const alsBeantwortet = a => { a.zustand = 'arbeitet'; a.detail = 'Antwort geschickt'; };

function abhaken(id) { beobachter.gelesen(id); aufgaben = aufgaben.filter(a => !a.ungelesen || id !== null && a.id !== id); }

ipcMain.on('tu', (e, was, d) => {
  if (was === 'bereit') { bereit = true; if (!config.gefragt) hinweis('Claude Island läuft', 'Ich melde mich, wenn Claude fertig ist oder dich braucht.'); frageErstes(); aktualisiere(); }
  else if (was === 'versteckt') { if (modus === 'weg') { fenster.hide(); formGlas([0, 0, 1, 1, 0, 0]); } }
  else if (was === 'fehler') notiz('ANZEIGE ' + String(d).slice(0, 500));
  else if (was === 'griff') { if (!zug) { zug = { x: screen.getCursorScreenPoint().x, lage: mitte(), los: false }; } }
  else if (was === 'los') { zug = null; speichere(); }
  // Klappt die Island genau unter einem Klick auf, zählt der noch nicht
  else if (Date.now() - gezeigtSeit < 600 && was !== 'oeffne') return;
  else if (was === 'oeffne') {
    const a = aufgaben.find(x => x.id === d) || meldung && meldung.a; if (!a) return;
    if (a.ungelesen || a.einmalig) abhaken(a.id);
    umgebung.oeffne(a); meldung = null; drueber = false; seitWechsel = 0; aktualisiere();
  }
  else if (was === 'antworte') {
    const f = annahme.nummer(d.nr); if (!f) { aktualisiere(); return; }
    if (d.ja && (!f.ja || f.optionen.length && !f.optionen.some(o => o.text === d.wahl))) return;
    if (annahme.antworte(f, d.ja, d.wahl)) {
      beantwortet.set(f.sitzung, Date.now());
      for (const a of aufgaben) if (a.id === f.sitzung) { alsBeantwortet(a); vorher.set(a.id, a.zustand); }
    }
    meldung = null; aktualisiere();
  }
  else if (was === 'knopf' && meldung && meldung.wahl) {
    const w = meldung.wahl, ja = d === 0; meldung = null;
    if (w === 'hook') { config.gefragt = 1; if (ja) schalteHook(true); frageErstes(); }
    else { config.gefragt = 2; if (ja) schalteAutostart(true); }
    speichere(); baueMenue(); aktualisiere();
  }
});

function schalteHook(an) {
  try { Eintrag.setze(einstellungen, an); hinweis(an ? 'Antworten per Knopf ist an' : 'Antworten per Knopf ist aus', an ? 'Gilt für neue Claude-Sitzungen, in laufenden meist sofort.' : 'Der Eintrag ist wieder entfernt.'); }
  catch (e) { notiz('HOOK ' + e.message); hinweis('Das hat nicht geklappt', 'Deine Claude-Einstellungen (settings.json) sind nicht lesbar. Ich habe nichts verändert.'); }
  baueMenue();
}
function schalteAutostart(an) {
  if (an && !/^(\/Users\/[^/]+)?\/Applications\//.test(eigenerPfad())) { hinweis('Erst in „Programme“ legen', 'Dann klappt auch der Start beim Anmelden.'); return; }
  try { Autostart.setze(an, eigenerPfad()); } catch (e) { notiz('AUTOSTART ' + e.message); }
}
const eigenerPfad = () => programm(process.execPath) || process.execPath;

// ---------- Fenster ----------
const flaeche = () => screen.getPrimaryDisplay().workArea;      // beginnt unter der Menüleiste, damit auch unter der Kamera-Aussparung
const mitte = () => { const f = flaeche(); return f.x + Math.max(110, Math.min(f.width - 110, config.lage * f.width)); };
function platziere() { const f = flaeche(); fenster.setBounds({ x: Math.round(mitte() - BREITE / 2), y: f.y, width: BREITE, height: HOEHE }); }

function formGlas(f) { if (glas) glas.form(f[0], HOEHE - f[1] - f[3], f[2], f[3], f[4], f[5]); }
ipcMain.on('form', (e, f) => { if (!Array.isArray(f) || f.length !== 6 || !f.every(Number.isFinite)) return; form = f; formGlas(f); });

// Das Fenster ist größer als die Pille. Klicks daneben gehen durch, darum entscheidet die Mausposition, ob es Klicks annimmt.
function mausTakt() {
  if (!fenster || fenster.isDestroyed() || !fenster.isVisible() || !form) return;
  const p = screen.getCursorScreenPoint(), b = fenster.getBounds(), x = p.x - b.x, y = p.y - b.y;
  if (zug) {
    const f = flaeche(), dx = p.x - zug.x; if (Math.abs(dx) > 6) zug.los = true;
    if (zug.los) { let m = Math.max(110, Math.min(f.width - 110, zug.lage - f.x + dx)); if (Math.abs(m - f.width / 2) < 14) m = f.width / 2; config.lage = m / f.width; platziere(); }
  }
  const drin = !!zug || modus !== 'weg' && x >= form[0] && x <= form[0] + form[2] && y >= form[1] - (form[1] <= RAND + 1 ? RAND : 0) && y <= form[1] + form[3];
  if (ignoriert !== !drin) { ignoriert = !drin; fenster.setIgnoreMouseEvents(!drin); }
  const k = drin ? x + ',' + y : '';
  if (k !== letzteMaus) { letzteMaus = k; fenster.webContents.send('maus', drin ? { x, y } : null); }
  if (drin !== drueber) { drueber = drin; seitWechsel = Date.now(); setTimeout(aktualisiere, drin ? 100 : 300); }
}

function baueMenue() {
  if (!tray) return;
  tray.setContextMenu(Menu.buildFromTemplate([
    { label: 'Ton', type: 'checkbox', checked: config.ton, click: i => { config.ton = i.checked; speichere(); if (i.checked) ton('fertig'); } },
    { label: 'Meldungen pausieren', type: 'checkbox', checked: pause, click: i => { pause = i.checked; } },
    { label: 'Antworten per Knopf', type: 'checkbox', checked: Eintrag.an(einstellungen), click: i => schalteHook(i.checked) },
    { label: 'Beim Anmelden starten', type: 'checkbox', checked: Autostart.an(), click: i => { schalteAutostart(i.checked); baueMenue(); } },
    { type: 'separator' },
    { label: 'Fertiges ausblenden', click: () => { abhaken(null); aktualisiere(); } },
    { label: 'In die Mitte setzen', click: () => { config.lage = .5; platziere(); speichere(); } },
    { type: 'separator' },
    { label: 'Claude Island beenden', click: () => app.quit() }
  ]));
}

// Bleibt offline: keine Nachlade-Dienste von Chromium
for (const s of ['disable-component-update', 'disable-background-networking']) app.commandLine.appendSwitch(s);
if (!app.requestSingleInstanceLock()) app.quit();
else app.whenReady().then(() => {
  if (app.dock) app.dock.hide();
  notiz(`START ${app.getVersion()} ${process.platform} ${process.arch} macOS ${process.getSystemVersion()}`);
  fenster = new BrowserWindow({
    width: BREITE, height: HOEHE, show: false, frame: false, transparent: true, backgroundColor: '#00000000', hasShadow: false, resizable: false, movable: false, minimizable: false, maximizable: false, fullscreenable: false,
    skipTaskbar: true, focusable: false, acceptFirstMouse: true, roundedCorners: false, title: 'Claude Island', ...(MAC ? { type: 'panel' } : {}),
    webPreferences: { preload: path.join(__dirname, 'preload.js'), sandbox: true, contextIsolation: true, nodeIntegration: false, backgroundThrottling: false, spellcheck: false }
  });
  fenster.setAlwaysOnTop(true, 'screen-saver');
  if (MAC) fenster.setVisibleOnAllWorkspaces(true, { visibleOnFullScreen: true, skipTransformProcessType: true });
  fenster.webContents.session.setPermissionRequestHandler((w, p, ok) => ok(false));
  fenster.webContents.setWindowOpenHandler(() => ({ action: 'deny' })); fenster.webContents.on('will-navigate', e => e.preventDefault());
  fenster.webContents.on('render-process-gone', (e, d) => { notiz('ANZEIGE weg ' + d.reason); bereit = false; signatur = ''; fenster.reload(); });
  platziere(); ladeGlas();
  annahme = new Annahme(ordner, aktualisiere);
  beobachter = new Beobachter({ wurzel: claude, appOrdner: process.env.CLAUDE_ISLAND_APPDATEN || path.join(heim, 'Library', 'Application Support', 'Claude', 'claude-code-sessions'), merkDatei: path.join(ordner, 'ungelesen.json'), vorne: a => umgebung.vorne(a), alle: process.argv.includes('--alle') });
  try { const bild = nativeImage.createFromPath(path.join(__dirname, 'trayTemplate.png')); bild.setTemplateImage(true); tray = new Tray(bild); tray.setToolTip('Claude Island'); } catch (e) { notiz('MENÜ ' + e.message); }
  baueMenue();
  fenster.loadFile(path.join(__dirname, 'fenster.html'));
  setInterval(takt, 400); setInterval(mausTakt, 40); setInterval(aktualisiere, 400);
  for (const w of ['display-metrics-changed', 'display-added', 'display-removed']) screen.on(w, platziere);
  powerMonitor.on('resume', platziere);
});
app.on('second-instance', () => { hinweis('Claude Island läuft schon', 'Einstellungen findest du oben in der Menüleiste.'); aktualisiere(); });
app.on('window-all-closed', () => { });
app.on('will-quit', () => { if (annahme) annahme.schliesse(); });
