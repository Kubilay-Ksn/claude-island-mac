'use strict';
// Zusätze, einzeln im Menü schaltbar: Schnellauftrag, Limit-Anzeige, Kurzfassung, Fokus, Tagesrückblick. Dazu die Meldung neuer Versionen.
// Nichts davon ruft eine KI auf oder kostet Nutzung. Übertragen aus Extras.cs der Windows-Fassung.
const fs = require('fs'), path = require('path'), os = require('os'), { spawn } = require('child_process'), { Sprache } = require('./daten');
const { S } = require('./wort');

const dauer = ms => { const s = Math.floor(ms / 1000), m = Math.floor(s / 60); return s < 60 ? Math.max(1, s) + S(' Sek', ' sec') : m < 60 ? m + S(' Min', ' min') : Math.floor(m / 60) + S(' Std ', ' h ') + m % 60 + S(' Min', ' min'); };
const aufgaben = n => n === 1 ? S('1 Aufgabe', '1 task') : n + S(' Aufgaben', ' tasks');

// Was heute fertig wurde: nur Titel, Beginn und Ende
class Tagebuch {
  // Der Tag beginnt um 4 Uhr, damit die Nachtschicht noch zum Vortag zählt
  static tag(t) { const d = new Date(t); d.setHours(d.getHours() - 4); return d.toDateString(); }
  constructor(datei) {
    this.datei = datei; this.alle = []; this.gezeigt = '';
    try { const o = JSON.parse(fs.readFileSync(datei, 'utf8')); this.gezeigt = String(o.gezeigt || ''); this.alle = o.fertig.filter(e => e && e.ende > 0 && e.beginn > 0); } catch { }
  }
  heute() { const t = Tagebuch.tag(Date.now()); return this.alle.filter(e => Tagebuch.tag(e.ende) === t); }
  merke(a) { this.alle.push({ titel: a.titel || S('Aufgabe', 'Task'), beginn: Math.min(a.beginn, a.ende), ende: a.ende }); this.sichere(); }
  sichere() { this.alle = this.heute(); try { fs.writeFileSync(this.datei, JSON.stringify({ gezeigt: this.gezeigt, fertig: this.alle }), { mode: 0o600 }); } catch { } }
  get anzahl() { return this.heute().length; }
  get zeit() { return this.heute().reduce((s, e) => s + e.ende - e.beginn, 0); }
  // Gleiche Chats zusammengefasst, längste zuerst
  zeilen(max) {
    const g = new Map(); for (const e of this.heute()) g.set(e.titel, (g.get(e.titel) || 0) + e.ende - e.beginn);
    const l = [...g].sort((a, b) => b[1] - a[1]), s = l.slice(0, max).map(([t, z]) => dauer(z) + '  ' + Sprache.kurz(t, 42));
    if (l.length > max) s.push(S('und ', 'and ') + (l.length - max) + S(' weitere', ' more')); return s.join('\n');
  }
  // Einmal am Abend, ab 20 Uhr
  faellig(jetzt = new Date()) { const h = jetzt.getHours(); return (h >= 20 || h < 4) && this.anzahl > 0 && this.gezeigt !== Tagebuch.tag(jetzt); }
  zeige() { this.gezeigt = Tagebuch.tag(Date.now()); this.sichere(); }
}

// Dein Claude-Limit. Die Werte kommen von Claude Code selbst, hier wird nichts geschätzt: Es wird alle zehn Minuten kurz gestartet und nur
// nach dem Stand gefragt, ohne Auftrag an ein Modell. Dazu der Wert, den es sich in .claude.json merkt, falls der neuer ist.
class Limit {
  constructor(datei) { this.datei = datei; this.kurz = this.woche = null; this.vom = this.stand = this.geprueft = this.gefragt = 0; this.fehler = null; }
  static eins(x) {
    if (!x || typeof x.utilization !== 'number' || typeof x.resets_at !== 'string') return null; const neu = Date.parse(x.resets_at);
    return neu ? { prozent: Math.max(0, Math.min(100, x.utilization)), neu } : null;
  }
  nimm(u, vom) { this.kurz = Limit.eins(u.five_hour); this.woche = Limit.eins(u.seven_day); this.vom = vom; }
  lies() {
    if (Date.now() - this.geprueft < 20000) return false; this.geprueft = Date.now();
    try {
      const am = fs.statSync(this.datei).mtimeMs; if (am === this.stand) return false;
      const c = JSON.parse(fs.readFileSync(this.datei, 'utf8')).cachedUsageUtilization; this.stand = am; const vom = c && Number(c.fetchedAtMs) || 0;
      if (!c || vom <= this.vom) return false; this.nimm(c.utilization || c, vom); return true;
    } catch { return false; }
  }
  static programm() {
    const h = os.homedir(), orte = [path.join(h, '.local/bin'), path.join(h, '.claude/local'), '/opt/homebrew/bin', '/usr/local/bin', ...(process.env.PATH || '').split(':')];
    for (const o of orte) { const p = path.join(o, 'claude'); try { if (path.isAbsolute(p) && fs.statSync(p).isFile()) { fs.accessSync(p, fs.constants.X_OK); return p; } } catch { } }
    return null;
  }
  // Dauert ein paar Sekunden.  true: es gibt neue Werte
  frage() {
    if (Date.now() - this.gefragt < 6e5) return Promise.resolve(false); this.gefragt = Date.now();
    const exe = Limit.programm(); if (!exe) { this.fehler = 'claude nicht gefunden'; return Promise.resolve(false); }
    return new Promise(ok => {
      // Mit npm eingerichtet, braucht claude auch node. Das liegt meist im selben Ordner
      const p = spawn(exe, ['-p', '--input-format', 'stream-json', '--output-format', 'stream-json', '--verbose', '--setting-sources', '', '--no-session-persistence'], { cwd: os.tmpdir(), stdio: ['pipe', 'pipe', 'ignore'], env: { ...process.env, PATH: path.dirname(exe) + ':/opt/homebrew/bin:/usr/local/bin:' + (process.env.PATH || '/usr/bin:/bin') } });
      let rest = '', fertig = false;
      const ende = (r, f) => { if (fertig) return; fertig = true; clearTimeout(frist); this.fehler = f; if (r) this.nimm(r, Date.now()); try { p.stdin.end(); } catch { } setTimeout(() => p.kill(), 3000).unref(); ok(!!r); };
      const frist = setTimeout(() => ende(null, 'keine Antwort'), 25000);
      p.on('error', e => ende(null, e.message)); p.on('exit', () => ende(null, 'keine Antwort')); p.stdin.on('error', () => { });
      p.stdout.setEncoding('utf8'); p.stdout.on('data', t => {
        const z = (rest + t).split('\n'); rest = z.pop();
        for (const x of z) if (x.includes('"control_response"')) { let o = null; try { o = JSON.parse(x); } catch { } const r = o && o.response && o.response.response && o.response.response.rate_limits; ende(r, r ? null : 'kein Limit gemeldet'); }
      });
      p.stdin.write('{"type":"control_request","request_id":"limit","request":{"subtype":"get_usage"}}\n');
    });
  }
  // Nach dem Zurücksetzen ist der alte Wert falsch, dann lieber keiner
  static gilt(f) { return !!f && f.neu > Date.now(); }
  get knapp() { const l = [this.kurz, this.woche].filter(Limit.gilt).sort((a, b) => b.prozent - a.prozent); return l[0] || null; }
  get text() {
    const wann = t => { const d = new Date(t), u = d.toLocaleTimeString(S('de-DE', 'en-GB'), { hour: '2-digit', minute: '2-digit' }); return d.toDateString() === new Date().toDateString() ? u : d.toLocaleDateString(S('de-DE', 'en-GB'), { weekday: 'short' }) + ' ' + u; };
    const s = []; if (Limit.gilt(this.kurz)) s.push(S('5 Std: ', '5 h: ') + Math.round(this.kurz.prozent) + S(' %, neu ', ' %, resets ') + wann(this.kurz.neu)); if (Limit.gilt(this.woche)) s.push(S('Woche: ', 'Week: ') + Math.round(this.woche.prozent) + S(' %, neu ', ' %, resets ') + wann(this.woche.neu));
    if (!s.length) return null; const alt = Math.floor((Date.now() - this.vom) / 6e4); if (alt >= 60) s.push(S('Stand vor ', 'as of ') + (alt < 2880 ? Math.floor(alt / 60) + S(' Std', ' h ago') : Math.floor(alt / 1440) + S(' Tagen', ' days ago')));
    return s.join('  ·  ');
  }
}

// Meldet neue Fassungen aus dem öffentlichen Repository und richtet sie auf Klick ein. Fragt einmal am Tag eine kleine Textdatei ab.
const ORT = 'Kubilay-Ksn/claude-island-mac';
const neuer = (a, b) => { const x = a.split('.').map(Number), y = b.split('.').map(Number); for (let i = 0; i < 3; i++) if (x[i] !== y[i]) return x[i] > y[i]; return false; };
class Neuheit {
  constructor(nummer, zweig) { this.nummer = nummer; this.zweig = zweig || 'heads/main'; this.probe = !!zweig; this.neu = null; this.fehler = null; this.gefragt = Date.now() - 864e5 + (zweig ? 8e3 : 4e4); }
  get faellig() { return Date.now() - this.gefragt >= 864e5; }
  async frage() {
    this.gefragt = Date.now();
    try {
      const r = await fetch(`https://raw.githubusercontent.com/${ORT}/${this.zweig.replace(/^heads\//, '')}/version.txt`, { signal: AbortSignal.timeout(20000) }); if (!r.ok) throw new Error('Antwort ' + r.status);
      const t = (await r.text()).trim(); this.neu = /^\d{1,4}\.\d{1,4}\.\d{1,4}$/.test(t) && (this.probe || neuer(t, this.nummer)) ? t : null; this.fehler = null;
    } catch (e) { this.fehler = e.message; this.gefragt = Date.now() - 22 * 36e5; }      // offline: in zwei Stunden nochmal
  }
  // Lädt die neue Fassung und richtet sie ein, danach startet die Island neu. Klappt etwas nicht, läuft die alte einfach weiter.
  hole() {
    const t = 'set -e; o="$(mktemp -d)"; trap \'rm -rf "$o"\' EXIT; /usr/bin/curl -fsSL --retry 2 "$1" | /usr/bin/tar -xz -C "$o" --strip-components 1; /bin/bash "$o/mac/installieren.sh" > "$HOME/.claude-island/update.txt" 2>&1';
    spawn('/bin/bash', ['-c', t, 'update', `https://github.com/${ORT}/archive/refs/${this.zweig}.tar.gz`], { detached: true, stdio: 'ignore', cwd: os.tmpdir() }).on('error', () => { }).unref();
  }
}

// Offizieller Link der Claude-App: neue Claude-Code-Sitzung mit vorausgefülltem Text
const auftrag = t => 'claude://code/new?q=' + encodeURIComponent(t.trim());

module.exports = { Tagebuch, Limit, Neuheit, neuer, auftrag, dauer, aufgaben };
