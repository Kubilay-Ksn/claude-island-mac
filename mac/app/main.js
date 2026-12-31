'use strict';
const { app, BrowserWindow, Tray, nativeImage, screen, ipcMain, powerMonitor, globalShortcut, shell, systemPreferences } = require('electron');
const fs = require('fs'), path = require('path'), os = require('os');
const { Beobachter } = require('./daten'), { Annahme, Eintrag } = require('./antwort'), { Umgebung, Autostart, Mitlauf, programm } = require('./umgebung'), { spiele, KLAENGE } = require('./ton');
const Wort = require('./wort'), { S } = Wort;
const { Tagebuch, Limit, Neuheit, auftrag, dauer, aufgaben: mitZahl } = require('./extras'), { sammeln, fallen, alsZahlen, PILLE } = require('./tropfen');

const MAC = process.platform === 'darwin', BREITE = 460, HOEHE = 600, RAND = 8;
const heim = os.homedir(), ordner = path.join(heim, '.claude-island');
const claude = process.env.CLAUDE_CONFIG_DIR || path.join(heim, '.claude'), einstellungen = path.join(claude, 'settings.json');
fs.mkdirSync(ordner, { recursive: true, mode: 0o700 }); try { fs.chmodSync(ordner, 0o700); } catch { }
const configPfad = path.join(ordner, 'einstellungen.json'), logPfad = path.join(ordner, 'log.txt');
let config = { ton: true, lage: .5, gefragt: 0, prisma: false, schnell: true, limit: true, kurz: true, tropfen: true, klang: 'tief', notch: false, sprache: null, rueckblick: true, updates: true, gemeldet: '', fokusBis: 0 }; try { config = { ...config, ...JSON.parse(fs.readFileSync(configPfad, 'utf8')) }; } catch { }
if (!(config.lage >= 0 && config.lage <= 1)) config.lage = .5;
const spracheWaehlen = () => { let l = 'en'; try { l = app.getPreferredSystemLanguages()[0] || l; } catch { } Wort.setze((config.sprache || l.slice(0, 2)) !== 'de'); };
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
// Nur für den Test: Schnellauftrag ins Protokoll statt an Claude, und Updates aus einem anderen Zweig dieses Repositorys
const probe = (process.argv.find(a => /^--probe=heads\/[\w./-]+$/.test(a)) || '').slice(8) || null;
const tagebuch = new Tagebuch(path.join(ordner, 'heute.json')), neuheit = new Neuheit(app.getVersion(), probe);
const limit = new Limit(process.env.CLAUDE_CONFIG_DIR ? path.join(claude, '.claude.json') : path.join(heim, '.claude.json'));
let menue = null, eingabeAuf = false, kuerzelBelegt = false, tropft = false, nahtlos = false, updateLaeuft = false, limitFragt = false;
const KUERZEL = 'Control+Alt+I', fokus = () => Date.now() < config.fokusBis, eingerichtet = () => /^(\/Users\/[^/]+)?\/Applications\//.test(eigenerPfad());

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
  notiz('GLAS ' + !!glas); stil();
}
const prismatisch = () => config.prisma && !config.notch;
let selbst = false, ecke = 0;      // selbst: macOS bringt das klare Glas mit (ab 26)
function stil() { if (glas) selbst = glas.stil(prismatisch()); if (glas && prismatisch()) notiz('PRISMA ' + (selbst ? 'klares Glas von macOS' : 'nur der Rand aus Glas')); }
// Vor macOS 26: Schablone für den Glasrand, außen voll, nach innen auslaufend
function schablone(r) {
  const n = (2 * r + 2) * 2, b = Buffer.alloc(n * n * 4), R = 2 * r, breit = 15;
  for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) {
    const dx = Math.max(R - x - .5, x + .5 - (n - R), 0), dy = Math.max(R - y - .5, y + .5 - (n - R), 0), tief = dx && dy ? R - Math.hypot(dx, dy) : Math.min(R - dx, R - dy);
    b.fill(Math.round(255 * Math.max(0, Math.min(1, tief + .5)) * Math.pow(Math.max(0, 1 - Math.max(0, tief) / breit), .8)), (y * n + x) * 4, (y * n + x) * 4 + 4);
  }
  return nativeImage.createFromBitmap(b, { width: n, height: n }).toPNG();
}

const ton = art => { try { notiz('TON ' + art + ' ' + spiele(art, ordner, modul, config.klang)); } catch (e) { notiz('TON ' + e.message); } };

// ---------- Texte ----------
function kopf(a) {
  if (a.zustand === 'wartet') return a.warteArt;
  if (a.zustand === 'fehler') return S('Claude ist hängen geblieben', 'Claude got stuck');
  return a.frage ? S('Fertig, mit einer Frage', 'Done, with a question') : S('Fertig nach ', 'Done after ') + dauer(a.ende - a.beginn);
}

// ---------- Ablauf ----------
let runden = 0, mitlauf = null;
function takt() {
  if (runden++ % 3 === 0 && (aufgaben.length || meldung)) umgebung.schaue();
  try { neu(beobachter.runde()); } catch (e) { notiz('RUNDE ' + e.stack); }
  if (config.limit && runden % 25 === 1 && !limitFragt) {
    if (limit.lies()) aktualisiere();
    if (aufgaben.length || menue) { limitFragt = true; limit.frage().then(n => { limitFragt = false; if (n || probe) notiz('LIMIT ' + (limit.text || 'ohne Wert')); if (limit.fehler) notiz('LIMIT ' + limit.fehler); aktualisiere(); }); }
  }
  if (runden % 75 === 5 && config.rueckblick && !pause && !fokus() && tagebuch.faellig()) { tagebuch.zeige(); zeigeTag(); }
  if (MAC && runden % 6 === 3 && !tropft && !updateLaeuft && Autostart.art() === 'claude') mitlauf.zu().then(zu => { if (zu && !menue && !eingabeAuf && !tropft) { notiz('CLAUDE ist zu'); verabschiede(); } });
  if (config.updates && runden % 25 === 10 && neuheit.faellig && eingerichtet()) neuheit.frage().then(updateMelden);
}

function neu(liste) {
  for (const a of liste) {
    if (!a.hostId) umgebung.heimat(a.pid);
    const am = beantwortet.get(a.id);
    if (am) { if (Date.now() - am > 3000) beantwortet.delete(a.id); else if (a.zustand === 'wartet') alsBeantwortet(a); }
    if (config.rueckblick && a.einmalig && a.zustand === 'fertig') tagebuch.merke(a);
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
  if (pause || umgebung.vorne(a) || fokus() && a.zustand !== 'wartet') return;
  schlange.push({ nr: ++meldungNr, a, kopf: kopf(a), text: a.detail, dauer: a.zustand === 'fertig' ? 7 : 10 });
  if (config.ton && !fokus()) ton(a.zustand === 'fertig' ? 'fertig' : 'braucht');
}
const hinweis = (k, t) => schlange.push({ nr: ++meldungNr, kopf: k, text: t, dauer: 6 });

const zeigeTag = () => schlange.push({ nr: ++meldungNr, kopf: S('Heute: ', 'Today: ') + `${mitZahl(tagebuch.anzahl)} in ${dauer(tagebuch.zeit)}`, text: tagebuch.zeilen(5), dauer: 15, zeichen: 'fertig' });
function updateMelden() {
  if (neuheit.fehler) notiz('UPDATE ' + neuheit.fehler); aktualisiere(); if (!neuheit.neu || config.gemeldet === neuheit.neu) return;
  config.gemeldet = neuheit.neu; speichere(); schlange.push({ nr: ++meldungNr, kopf: S('Neue Version ', 'New version ') + neuheit.neu, text: S('Dauert etwa eine Minute, danach startet die Island neu.', 'Takes about a minute, then the Island restarts.'), dauer: 12, wahl: 'update', knoepfe: [S('Aktualisieren', 'Update'), S('Später', 'Later')] });
}
function aktualisiereApp() {
  if (updateLaeuft || !neuheit.neu) return; updateLaeuft = true; menue = null; notiz('UPDATE holt ' + neuheit.neu); hinweis(S('Update wird geladen', 'Downloading update'), S('Die Island startet gleich von selbst neu.', 'The Island will restart by itself.')); neuheit.hole();
  setTimeout(() => { updateLaeuft = false; hinweis(S('Das Update hat nicht geklappt', 'The update did not work'), S('Deine bisherige Version läuft weiter. Versuch es später nochmal über das Menü.', 'Your current version keeps running. Try again later from the menu.')); }, 3e5);
}

// Einmal beim ersten Start fragen, statt ungefragt etwas einzutragen
function frageErstes() {
  if (config.gefragt < 1 && !Eintrag.an(einstellungen)) { schlange.push({ nr: ++meldungNr, kopf: S('Direkt hier antworten?', 'Answer right here?'), text: S('Dann kannst du Claudes Rückfragen mit einem Klick in der Island beantworten. Dafür kommt ein Eintrag (Hook) in deine Claude-Einstellungen. Abschalten geht jederzeit im Menü unter „Mehr“.', 'Then you can answer Claude\'s questions with one click in the Island. This adds an entry (hook) to your Claude settings. Turn it off any time in the menu under “More”.'), dauer: 1e6, wahl: 'hook', knoepfe: [S('Einschalten', 'Turn on'), S('Nein danke', 'No thanks')] }); return; }
  if (config.gefragt < 2 && MAC && !Autostart.art()) { schlange.push({ nr: ++meldungNr, kopf: S('Zusammen mit Claude starten?', 'Start together with Claude?'), text: S('Dann geht die Island mit der Claude-App oder Claude Code im Terminal auf und auch wieder zu.', 'Then the Island opens with the Claude app or Claude Code in the terminal, and closes with it too.'), dauer: 1e6, wahl: 'autostart', knoepfe: [S('Ja, gern', 'Yes, please'), S('Nein danke', 'No thanks')] }); return; }
}

function aktualisiere() {
  if (!bereit || tropft) return;
  const jetzt = Date.now(), seit = jetzt - seitWechsel;
  const offen = drueber && seit > 90 || !drueber && modus === 'liste' && seit < 280;
  if (meldung && (drueber || menue || eingabeAuf)) meldungBis = Math.max(meldungBis, jetzt + 2500);
  if (meldung && jetzt > meldungBis) meldung = null;
  // Eine offene Einrichtungsfrage macht Platz, wenn Claude etwas meldet, und kommt danach wieder
  if (meldung && meldung.wahl && schlange.some(m => m.a)) { schlange.push(meldung); meldung = null; }
  if (!meldung) schlange.sort((x, y) => (y.a ? 1 : 0) - (x.a ? 1 : 0));
  while (!meldung && schlange.length) { const m = schlange.shift(); if (ueberholt(m)) continue; meldung = m; meldungBis = jetzt + m.dauer * 1000; }
  if (menue && drueber) menue.bis = Math.max(menue.bis, jetzt + 5000);
  if (menue && jetzt > menue.bis) menue = null;
  const ziel = eingabeAuf ? 'eingabe' : menue ? 'menue' : meldung ? 'meldung' : !aufgaben.length ? 'weg' : offen ? 'liste' : 'kompakt';
  const mitFrage = a => { const f = a.zustand === 'wartet' ? annahme.fuer(a.id) : null; return { ...a, kopf: kopf(a), anfrage: f && { nr: f.nr, text: f.text, optionen: f.optionen, ja: f.ja } }; };
  const voll = config.limit && limit.knapp, bild = { modus: ziel, glas: !!glas, stil: config.notch ? 2 : glas && config.prisma ? 1 : 0, en: Wort.istEnglisch(), kurz: config.kurz, ort: ort() };
  if (ziel === 'menue') bild.menue = menueBild();
  else if (ziel === 'eingabe') ;
  else if (ziel === 'meldung') bild.meldung = { nr: meldung.nr, zeichen: meldung.zeichen, kopf: meldung.kopf, text: meldung.text, knoepfe: meldung.knoepfe, a: meldung.a && mitFrage(meldung.a) };
  else if (ziel !== 'weg') { bild.aufgaben = aufgaben.map(mitFrage); if (voll) bild.limit = { prozent: Math.round(voll.prozent), text: limit.text }; }
  const sig = JSON.stringify(bild, (k, v) => k === 'ende' || k === 'pid' ? undefined : v);
  if (sig === signatur) return;
  // Im Menü darf gleich weitergeklickt werden, sonst schützt die Pause vor Klicks auf etwas, das eben erst aufging
  if (ziel !== 'menue' || modus !== 'menue') gezeigtSeit = jetzt;
  signatur = sig; modus = ziel; if (nahtlos) { bild.nahtlos = PILLE; nahtlos = false; }
  if ((ziel !== 'weg' || config.notch) && !fenster.isVisible()) { platziere(); fenster.showInactive(); fenster.setAlwaysOnTop(true, 'screen-saver'); }
  fenster.webContents.send('stand', bild);
}

// ---------- Eigenes Menü ----------
function menueBild() {
  if (menue.mehr) return {
    mehr: true, tropfen: config.tropfen, klang: config.klang, ton: config.ton, hook: Eintrag.an(einstellungen), autostart: Autostart.art(), updates: eingerichtet() ? config.updates : null, nummer: app.getVersion()
  };
  const n = tagebuch.anzahl, rest = Math.ceil((config.fokusBis - Date.now()) / 6e4);
  return {
    stil: config.notch ? 2 : config.prisma ? 1 : 0, ton: config.ton, pause, heute: config.rueckblick && n > 0, update: updateLaeuft ? null : neuheit.neu, schalter: [
      ['schnell', S('Schnellauftrag', 'Quick task'), kuerzelBelegt ? S('⌃ ⌥ I ist von einem anderen Programm belegt', '⌃ ⌥ I is taken by another app') : S('⌃ ⌥ I drücken, Satz tippen, Enter', 'Press ⌃ ⌥ I, type, hit Enter'), config.schnell],
      ['limit', S('Limit-Anzeige', 'Usage limit'), !config.limit ? S('Ring zeigt, wie viel vom Claude-Limit weg ist', 'A ring shows how much of your limit is used') : limit.text || S('Claude hat noch keine Werte gemeldet', 'No values from Claude yet'), config.limit],
      ['kurz', S('Kurzfassung', 'Summary'), S('Zwei Sätze zu jeder fertigen Aufgabe', 'Two sentences for every finished task'), config.kurz],
      ['fokus', S('Fokus', 'Focus'), rest > 0 ? S(`Noch ${rest} Min, nur Rückfragen kommen durch`, `${rest} min left, only questions get through`) : S('Eine Stunde Ruhe, nur Rückfragen kommen durch', 'One quiet hour, only questions get through'), rest > 0],
      ['rueckblick', S('Tagesrückblick', 'Daily review'), !config.rueckblick || !n ? S('Abends um 20 Uhr, was Claude geschafft hat', 'At 8 pm, what Claude got done today') : S('Heute ', 'Today ') + `${mitZahl(n)}, ${dauer(tagebuch.zeit)}`, config.rueckblick]]
  };
}
const oeffneMenue = () => { if (tropft) return; if (eingabeAuf) eingabe(false); menue = menue ? null : { bis: Date.now() + 12000 }; if (!menue) { drueber = false; seitWechsel = 0; } aktualisiere(); };
const waehle = (prisma, notch) => { config.prisma = prisma; config.notch = notch; ecke = 0; stil(); platziere(); if (notch) formGlas([0, 0, 1, 1, 0, 0]); };
const TAT = {
  zu: () => { menue = null; drueber = false; seitWechsel = 0; }, mehr: () => { menue.mehr = true; }, zurueck: () => { menue.mehr = false; },
  liquid: () => waehle(false, false), prisma: () => waehle(true, false), notch: () => waehle(config.prisma, true),
  deutsch: () => { config.sprache = 'de'; spracheWaehlen(); }, english: () => { config.sprache = 'en'; spracheWaehlen(); },
  tropfen: () => { config.tropfen = !config.tropfen; if (tropftLaut()) ton('start'); }, ...Object.fromEntries(KLAENGE.map(k => ['klang-' + k, () => { config.klang = k; if (tropftLaut()) ton('start'); }])),
  schnell: () => { config.schnell = !config.schnell; kuerzeln(); }, limit: () => { config.limit = !config.limit; }, kurz: () => { config.kurz = !config.kurz; }, rueckblick: () => { config.rueckblick = !config.rueckblick; }, updates: () => { config.updates = !config.updates; },
  fokus: () => { config.fokusBis = fokus() ? 0 : Date.now() + 36e5; }, ton: () => { config.ton = !config.ton; if (config.ton) ton('fertig'); }, pause: () => { pause = !pause; },
  heute: () => { menue = null; zeigeTag(); }, update: aktualisiereApp, hook: () => schalteHook(!Eintrag.an(einstellungen)), autostart: () => schalteAutostart('anmelden'), mitclaude: () => schalteAutostart('claude'),
  fertiges: () => { abhaken(null); menue = null; }, mitte: () => { config.lage = .5; platziere(); }, beenden: verabschiede
};

// ---------- Schnellauftrag ----------
function kuerzeln() {
  globalShortcut.unregister(KUERZEL); kuerzelBelegt = false; if (!config.schnell) return;
  try { kuerzelBelegt = !globalShortcut.register(KUERZEL, () => eingabe(!eingabeAuf)); } catch { kuerzelBelegt = true; } if (kuerzelBelegt) notiz('KÜRZEL belegt');
}
// Nur solange du tippst, darf die Island die Tastatur haben. Das Programm davor bleibt dabei das aktive.
function eingabe(auf) {
  if (auf === eingabeAuf || tropft) return; eingabeAuf = auf; if (auf) menue = null; else { drueber = false; seitWechsel = 0; }
  if (auf) fenster.setFocusable(true); aktualisiere();
  if (auf) { fenster.focus(); fenster.webContents.focus(); } else { fenster.blur(); fenster.setFocusable(false); }
}
async function schicke(text) {
  const t = String(text || '').trim().slice(0, 600); eingabe(false); if (!t) return; if (probe) { notiz('AUFTRAG ' + auftrag(t)); return; }
  try { await shell.openExternal(auftrag(t)); fenster.webContents.send('leer'); } catch (e) { notiz('AUFTRAG ' + e.message); hinweis(S('Claude lässt sich nicht öffnen', 'Claude could not be opened'), S('Ist die Claude-App installiert? Dein Satz steht beim nächsten Mal noch da.', 'Is the Claude app installed? Your text will still be there next time.')); }
}

// ---------- Tropfen ----------
const bewegt = () => { try { return !!probe || !systemPreferences.getAnimationSettings().prefersReducedMotion; } catch { return true; } };
const tropftLaut = () => config.ton && config.tropfen && !fokus();
function tropfen(name, bild) {
  if (tropftLaut()) ton(name === 'Start' ? 'start' : 'ende');
  const { width, height } = screen.getPrimaryDisplay().bounds, los = Date.now(); let bilder = 0;
  return new Promise(ok => {
    const t = setInterval(() => {
      let l = null, f = ''; try { l = bild((Date.now() - los) / 1000); if (l) { modul.tropfen(width, height, alsZahlen(l, height)); bilder++; return; } } catch (e) { f = ' FEHLER ' + e.message; }
      clearInterval(t); notiz(`TROPFEN ${name} ${bilder} Bilder in ${((Date.now() - los) / 1000).toFixed(2)} s${f}`); ok(() => { try { modul.tropfen(width, height); } catch { } });
    }, 15);
  });
}
async function aufgehen(danach) {
  if (!glas || !bewegt()) { danach(); return; }
  tropft = true; const y = flaeche().y + (config.notch ? 0 : RAND) + PILLE.h / 2, x = fensterX() + pilleLinks(PILLE.b) + PILLE.b / 2, weg = await tropfen('Start', t => sammeln(t, x, y));
  tropft = false; nahtlos = true; danach(); setTimeout(weg, 120);
}
async function verabschiede() {
  if (tropft) return; if (!glas || !bewegt()) { app.quit(); return; }
  const b = fenster.getBounds(), da = modus !== 'weg' && form, [x, y, w, h, r] = da ? [b.x + form[0] + form[2] / 2, b.y + form[1] + form[3] / 2, form[2], form[3], form[4]] : [fensterX() + pilleLinks(PILLE.b) + PILLE.b / 2, flaeche().y + (config.notch ? 0 : RAND) + PILLE.h / 2, PILLE.b, PILLE.h, PILLE.h / 2], boden = screen.getPrimaryDisplay().bounds.height;
  tropft = true; setTimeout(() => fenster.hide(), 35); await tropfen('Ende', t => fallen(t, x, y, w, h, r, boden)); try { modul.tropfen(1, 1); } catch { } setTimeout(() => app.quit(), tropftLaut() ? 750 : 0);
}

const alsBeantwortet = a => { a.zustand = 'arbeitet'; a.detail = S('Antwort geschickt', 'Answer sent'); };

function abhaken(id) { beobachter.gelesen(id); aufgaben = aufgaben.filter(a => !a.ungelesen || id !== null && a.id !== id); }

ipcMain.on('tu', (e, was, d) => {
  if (was === 'bereit') { const erst = !bereit && !aufgegangen; bereit = aufgegangen = true; const danach = () => { hinweis(S('Claude Island läuft', 'Claude Island is running'), S('Ich melde mich, wenn Claude fertig ist oder dich braucht. Rechtsklick öffnet das Menü.', 'I will tell you when Claude is done or needs you. Right-click opens the menu.')); frageErstes(); aktualisiere(); }; if (erst) aufgehen(danach); else aktualisiere(); }
  else if (was === 'rechts') oeffneMenue();
  else if (was === 'schicke') { if (eingabeAuf) schicke(d); }
  else if (was === 'abbruch') eingabe(false);
  else if (was === 'versteckt') { if (modus === 'weg' && !config.notch) { fenster.hide(); formGlas([0, 0, 1, 1, 0, 0]); } }
  else if (was === 'fehler') notiz('ANZEIGE ' + String(d).slice(0, 500));
  else if (was === 'griff') { if (!zug) { zug = { x: screen.getCursorScreenPoint().x, lage: mitte(), los: false }; clearInterval(zugTakt); zugTakt = setInterval(mausTakt, 8); } }
  else if (was === 'los') { zug = null; clearInterval(zugTakt); speichere(); }
  // Klappt die Island genau unter einem Klick auf, zählt der noch nicht
  else if (Date.now() - gezeigtSeit < 600 && was !== 'oeffne') return;
  else if (was === 'menue' && menue && Object.hasOwn(TAT, d)) { menue.bis = Date.now() + 12000; TAT[d](); speichere(); aktualisiere(); }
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
    else if (w === 'autostart') { config.gefragt = 2; if (ja && Autostart.art() !== 'claude') schalteAutostart('claude'); }
    else if (ja) aktualisiereApp();
    speichere(); aktualisiere();
  }
});

function schalteHook(an) {
  try { Eintrag.setze(einstellungen, an); hinweis(an ? S('Antworten per Knopf ist an', 'Answering by button is on') : S('Antworten per Knopf ist aus', 'Answering by button is off'), an ? S('Gilt für neue Claude-Sitzungen, in laufenden meist sofort.', 'Applies to new Claude sessions, usually right away in running ones.') : S('Der Eintrag ist wieder entfernt.', 'The entry has been removed.')); }
  catch (e) { notiz('HOOK ' + e.message); hinweis(S('Das hat nicht geklappt', 'That did not work'), S('Deine Claude-Einstellungen (settings.json) sind nicht lesbar. Ich habe nichts verändert.', 'Your Claude settings (settings.json) cannot be read. I changed nothing.')); }
}
// Beide Arten schließen sich aus. Nochmal dieselbe schaltet ab
function schalteAutostart(art) {
  const an = Autostart.art() !== art;
  if (an && !eingerichtet()) { hinweis(S('Erst in „Programme“ legen', 'Move it to “Applications” first'), S('Dann klappt auch der Start beim Anmelden.', 'Then starting at login works too.')); return; }
  Autostart.setze(an ? art : null, eigenerPfad(), claude).catch(e => notiz('AUTOSTART ' + e.message));
}
const eigenerPfad = () => programm(process.execPath) || process.execPath;

// ---------- Fenster ----------
// Beginnt unter der Menüleiste, damit auch unter der Kamera-Aussparung. Nur die Notch hängt ganz oben am Bildschirmrand.
const flaeche = () => { const d = screen.getPrimaryDisplay(), b = d.bounds, a = d.workArea; return config.notch ? { x: b.x, y: b.y, width: b.width, leiste: a.y - b.y } : { x: a.x, y: a.y, width: a.width, leiste: 0 }; };
const mitte = () => { const f = flaeche(), luft = config.notch ? 0 : 110; return f.x + Math.max(luft, Math.min(f.width - luft, config.lage * f.width)); };
// Das Fenster bleibt immer ganz auf dem Bildschirm. Am Rand rückt darum die Pille im Fenster zur Seite, damit auch Aufgeklapptes ganz zu sehen ist.
const fensterX = () => { const f = flaeche(); return Math.round(Math.max(f.x, Math.min(f.x + f.width - BREITE, mitte() - BREITE / 2))); };
// Für die Anzeige: Mitte im Fenster, ob links oder rechts der Bildschirm endet, und wie hoch die echte Kamera-Aussparung ist, falls die Notch über ihr liegt
function ort() {
  const f = flaeche(), x = fensterX(), kamera = f.leiste >= 32 && Math.abs(mitte() - f.x - f.width / 2) < 330 ? f.leiste : 0;
  return { m: Math.round(mitte() - x), l: x <= f.x, r: x >= f.x + f.width - BREITE, oben: kamera };
}
function pilleLinks(w) { const o = ort(), luft = config.notch ? 0 : RAND; return Math.max(luft, Math.min(BREITE - luft - w, o.m - w / 2)); }
let letzterOrt = '';
function platziere() {
  const f = flaeche(), o = ort(), t = JSON.stringify(o); fenster.setBounds({ x: fensterX(), y: f.y, width: BREITE, height: HOEHE });
  if (t !== letzterOrt) { letzterOrt = t; fenster.webContents.send('ort', o); }
}

function formGlas(f) {
  if (glas && prismatisch() && !selbst && Math.round(f[4]) !== ecke) { ecke = Math.round(f[4]); if (ecke > 0) glas.rand(schablonen.get(ecke) || schablonen.set(ecke, schablone(ecke)).get(ecke), ecke); }
  if (glas) glas.form(f[0], HOEHE - f[1] - f[3], f[2], f[3], f[4], config.notch ? 0 : f[5]);
}
const schablonen = new Map(); let zugTakt = null, aufgegangen = false;
ipcMain.on('form', (e, f) => { if (!Array.isArray(f) || f.length !== 6 || !f.every(Number.isFinite)) return; form = f; formGlas(f); });

// Das Fenster ist größer als die Pille. Klicks daneben gehen durch, darum entscheidet die Mausposition, ob es Klicks annimmt.
function mausTakt() {
  if (!fenster || fenster.isDestroyed() || !fenster.isVisible() || !form) return;
  const p = screen.getCursorScreenPoint(), b = fenster.getBounds(), x = p.x - b.x, y = p.y - b.y;
  if (zug) {
    const f = flaeche(), dx = p.x - zug.x; if (Math.abs(dx) > 6) zug.los = true;
    if (zug.los) { const luft = config.notch ? 0 : 110; let m = Math.max(luft, Math.min(f.width - luft, zug.lage - f.x + dx)); if (Math.abs(m - f.width / 2) < 14) m = f.width / 2; config.lage = m / f.width; platziere(); }
  }
  const drin = !!zug || (modus !== 'weg' || config.notch) && x >= form[0] && x <= form[0] + form[2] && y >= form[1] - (form[1] <= RAND + 1 ? RAND : 0) && y <= form[1] + form[3];
  if (ignoriert !== !drin) { ignoriert = !drin; fenster.setIgnoreMouseEvents(!drin); }
  const k = drin ? x + ',' + y : '';
  if (k !== letzteMaus) { letzteMaus = k; fenster.webContents.send('maus', drin ? { x, y } : null); }
  if (drin !== drueber) { drueber = drin; seitWechsel = Date.now(); setTimeout(aktualisiere, drin ? 100 : 300); }
}

// Keine Nachlade-Dienste von Chromium. Ins Netz geht nur die tägliche Frage nach einer neuen Version (abschaltbar) und das Update selbst.
for (const s of ['disable-component-update', 'disable-background-networking']) app.commandLine.appendSwitch(s);
if (!app.requestSingleInstanceLock()) app.quit();
else app.whenReady().then(() => {
  if (app.dock) app.dock.hide();
  notiz(`START ${app.getVersion()} ${process.platform} ${process.arch} macOS ${process.getSystemVersion()}`);
  spracheWaehlen();
  fenster = new BrowserWindow({
    enableLargerThanScreen: true,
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
  try { const bild = nativeImage.createFromPath(path.join(__dirname, 'trayTemplate.png')); bild.setTemplateImage(true); tray = new Tray(bild); tray.setToolTip('Claude Island'); for (const k of ['click', 'right-click']) tray.on(k, oeffneMenue); } catch (e) { notiz('MENÜ ' + e.message); }
  fenster.on('blur', () => { if (eingabeAuf) eingabe(false); });      // woanders hingeklickt: zu, der Text bleibt stehen
  if (limit.lies()) signatur = ''; kuerzeln();
  fenster.loadFile(path.join(__dirname, 'fenster.html'));
  mitlauf = new Mitlauf(claude); if (MAC && eingerichtet()) setTimeout(() => Autostart.pruefe(eigenerPfad(), claude).catch(e => notiz('AUTOSTART ' + e.message)), 3000);
  setInterval(takt, 400); setInterval(mausTakt, 40); setInterval(aktualisiere, 400);
  for (const w of ['display-metrics-changed', 'display-added', 'display-removed']) screen.on(w, platziere);
  powerMonitor.on('resume', platziere);
});
app.on('second-instance', () => { hinweis(S('Claude Island läuft schon', 'Claude Island is already running'), S('Ein Rechtsklick auf die Island öffnet das Menü, das Zeichen oben in der Menüleiste auch.', 'Right-click the Island to open the menu, or use the icon in the menu bar.')); aktualisiere(); });
app.on('window-all-closed', () => { });
app.on('will-quit', () => { if (annahme) annahme.schliesse(); });
