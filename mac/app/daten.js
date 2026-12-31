'use strict';
// Liest, was Claude Code selbst auf die Platte schreibt (nur lesend):
//   ~/.claude/sessions/<pid>.json          Status: busy | waiting | idle
//   ~/.claude/projects/*/<sitzung>.jsonl   Aufgabenliste, aktueller Schritt, letzte Antwort
// Übertragen aus Daten.cs der Windows-Fassung.
const fs = require('fs'), path = require('path');
const { S } = require('./wort');

const parse = t => { try { const o = JSON.parse(t); return o && typeof o === 'object' ? o : null; } catch { return null; } };
const str = v => typeof v === 'string' ? v : null;
const liste = v => Array.isArray(v) ? v : [];

const Sprache = {
  kurz(t, max) {
    if (!t) return null;
    t = t.replace(/\s+/g, ' ').trim();
    return t.length <= max ? t : t.slice(0, max - 1).trimEnd() + '…';
  },
  werkzeug(n, ein) {
    ein = ein || {};
    const datei = path.basename(str(ein.file_path) || str(ein.notebook_path) || '');
    switch (n) {
      case 'Bash': case 'PowerShell': return str(ein.description) || Sprache.kurz(str(ein.command), 90) || S('Führt einen Befehl aus', 'Running a command');
      case 'Edit': case 'NotebookEdit': return S('Bearbeitet ', 'Editing ') + datei;
      case 'Write': return S('Schreibt ', 'Writing ') + datei;
      case 'Read': return S('Liest ', 'Reading ') + datei;
      case 'Glob': case 'Grep': return S('Durchsucht Dateien', 'Searching files');
      case 'WebSearch': return S('Sucht im Web: ', 'Searching the web: ') + (Sprache.kurz(str(ein.query), 60) || '');
      case 'WebFetch': return S('Liest eine Webseite', 'Reading a web page');
      case 'Agent': case 'Task': return S('Teilaufgabe: ', 'Subtask: ') + (str(ein.description) || S('läuft', 'running'));
      case 'Skill': return S('Nutzt Skill ', 'Using skill ') + (str(ein.skill) || '');
      case 'ExitPlanMode': return S('Plan ansehen und freigeben', 'Review and approve the plan');
      case 'AskUserQuestion': return str((liste(ein.questions)[0] || {}).question) || S('Hat eine Frage', 'Has a question');
      case 'ToolSearch': return null;
    }
    if (n.startsWith('mcp__ccd_')) return null;
    if (n.includes('Browser') || n.includes('chrome')) return S('Arbeitet im Browser', 'Working in the browser');
    if (n.includes('computer-use')) return S('Bedient ein Programm', 'Using an app');
    if (n.startsWith('mcp__')) return S('Nutzt ', 'Using ') + n.slice(n.lastIndexOf('__') + 2).replace(/_/g, ' ');
    return S('Nutzt ', 'Using ') + n;
  },
  fehler(art, text) {
    if (art === 'rate_limit') return S('Dein Nutzungslimit ist erreicht.', 'You have reached your usage limit.');
    if (art === 'server_error') return S('Keine Verbindung zu Claude. Prüf dein Internet und schick die Nachricht nochmal.', 'No connection to Claude. Check your internet and send the message again.');
    if (art === 'authentication_failed') return S('Du musst dich bei Claude neu anmelden.', 'You need to sign in to Claude again.');
    return text;
  },
  zeilen(t) {
    if (!t) return [];
    t = t.replace(/```[\s\S]*?(```|$)/g, ' ').replace(/!?\[([^\]]*)\]\([^)]*\)/g, '$1');
    const ohneTitel = t.replace(/^\s*#{1,6}\s.*$/gm, ''); if (ohneTitel.trim()) t = ohneTitel;
    t = t.replace(/^\s*(#{1,6}|>|[-*+]|\d+\.)\s+/gm, '').replace(/\*\*|`/g, '');
    return t.split('\n').map(x => x.trim()).filter(x => x && !x.startsWith('|') && !x.startsWith('---'));
  },
  // Kurzfassung: die ersten beiden Sätze aus Claudes letzter Antwort, wörtlich. Eine Frage am Ende gehört dazu.
  zwei(t) {
    const s = Sprache.zeilen(t).flatMap(x => x.split(/(?<=[^\s\d.][.!?])\s+(?=[\p{Lu}\d„"])/u)).filter(x => x.length > 1); if (!s.length) return '';
    const wahl = s.slice(0, 2), letzter = s[s.length - 1]; if (letzter.endsWith('?') && !wahl.includes(letzter)) wahl[wahl.length - 1] = letzter;
    return Sprache.kurz(wahl.join(' '), 300);
  },
  fazit(t) {
    const z = Sprache.zeilen(t);
    if (!z.length) return { text: '', frage: false };
    const letzte = z[z.length - 1];
    if (letzte.endsWith('?')) return { text: Sprache.kurz(letzte.split(/(?<=[.!?])\s+/).pop(), 170), frage: true };
    return { text: Sprache.kurz(z[0], 170), frage: false };
  }
};

// Folgt einer Verlaufsdatei. Alte Dateien können über 100 MB groß sein, darum nur das Ende.
const MAX_START = 8 * 1024 * 1024;
class Verlauf {
  constructor(pfad) {
    this.pfad = pfad; this.pos = -1; this.rest = Buffer.alloc(0);
    this.offen = new Map(); this.neueTasks = new Map(); this.hintergrund = new Set();
    this.schritte = []; this.aktion = this.letzterText = this.prompt = null; this.beginn = 0; this.fehler = this.abgebrochen = false;
  }

  lies() {
    let f;
    try {
      f = fs.openSync(this.pfad, 'r');
      const lang = fs.fstatSync(f).size; let erste = false;
      if (this.pos < 0 || lang < this.pos) { this.pos = Math.max(0, lang - MAX_START); erste = this.pos > 0; this.rest = Buffer.alloc(0); }
      if (lang === this.pos) return;
      const buf = Buffer.alloc(lang - this.pos); let n = 0, r;
      while (n < buf.length && (r = fs.readSync(f, buf, n, buf.length - n, this.pos + n)) > 0) n += r;
      this.pos += n;
      const alle = Buffer.concat([this.rest, buf.subarray(0, n)]); let start = 0, i;
      while ((i = alle.indexOf(10, start)) >= 0) {
        if (erste) erste = false; else this.zeile(alle.toString('utf8', start, i));
        start = i + 1;
      }
      this.rest = Buffer.from(alle.subarray(start));
    } catch { } finally { if (f !== undefined) try { fs.closeSync(f); } catch { } }
  }

  zeile(z) {
    // Protokollzeilen können mehrere MB groß sein: gar nicht erst durchsuchen
    if (z.startsWith('{"type":"') && !/^\{"type":"(user|assistant|call-started)"/.test(z)) return;
    if (!z.includes('"type":"assistant"') && !z.includes('"type":"user"') && !z.startsWith('{"type":"call-started"')) return;
    const o = parse(z);
    if (!o || o.isSidechain === true) return;
    if (o.type === 'call-started') { this.offen.delete(o.toolUseId); return; }
    const inhalt = o.message && o.message.content;
    if (o.type === 'assistant') this.assistent(o, inhalt); else if (o.type === 'user') this.nutzer(o, inhalt);
  }

  assistent(o, teile) {
    if (!Array.isArray(teile)) return;
    const api = o.isApiErrorMessage === true; if (api) this.fehler = true;
    for (const p of teile) {
      if (!p) continue;
      if (p.type === 'text') {
        this.letzterText = api ? Sprache.fehler(o.error, p.text) : p.text;
        if (!api) { this.fehler = false; this.aktion = S('Schreibt eine Antwort', 'Writing an answer'); }
      } else if (p.type === 'tool_use') {
        this.fehler = false;
        const name = p.name || '', id = p.id || '';
        if (this.plan(name, p.input || {}, id)) continue;
        const text = Sprache.werkzeug(name, p.input);
        if (text === null) continue;
        this.aktion = text; this.offen.set(id, [name, text]);
      }
    }
  }

  nutzer(o, inhalt) {
    let text = str(inhalt);
    if (Array.isArray(inhalt)) {
      let ergebnis = false; text = '';
      for (const p of inhalt) {
        if (!p) continue;
        if (p.type === 'tool_result') {
          ergebnis = true;
          const id = p.tool_use_id, war = this.offen.get(id);
          if (war && (war[0] === 'AskUserQuestion' || war[0] === 'ExitPlanMode')) this.aktion = S('Denkt nach', 'Thinking');
          this.offen.delete(id);
          const neu = this.neueTasks.get(id);
          if (neu) {
            this.neueTasks.delete(id);
            const flach = typeof p.content === 'string' ? p.content : liste(p.content).map(x => (x && x.text) || '').join(' ');
            const m = /#(\d+)/.exec(flach); if (m) neu.id = m[1];
          }
        } else if (p.type === 'text') text += p.text + ' ';
      }
      if (ergebnis) { const bg = o.toolUseResult && o.toolUseResult.backgroundTaskId; if (bg) this.hintergrund.add(bg); return; }
    }
    text = (text || '').trim();
    if (text.startsWith('<task-notification')) { for (const m of text.matchAll(/<task-id>([^<]+)<\/task-id>/g)) this.hintergrund.delete(m[1]); return; }
    if (text.startsWith('[Request interrupted')) { this.abgebrochen = true; return; }
    if (o.isMeta === true || o.isCompactSummary === true || text.startsWith('<local-command') || text.startsWith('<command-name')) return;
    if (o.origin && o.origin.kind !== 'human') return;
    // Neuer Auftrag: alles Alte zurücksetzen
    this.schritte = []; this.offen.clear(); this.neueTasks.clear();
    this.aktion = S('Denkt nach', 'Thinking'); this.letzterText = null; this.fehler = this.abgebrochen = false; this.prompt = text;
    const d = Date.parse(o.timestamp); if (d) this.beginn = d;
  }

  // Aufgabenlisten: App-Liste (update_plan), TodoWrite, TaskCreate/TaskUpdate
  plan(name, ein, id) {
    const aus = k => liste(ein[k]).map(i => ({ text: (i && str(i.content)) || '', status: (i && str(i.status)) || 'pending' }));
    if (name.endsWith('__update_plan')) {
      const neu = aus('items'); if (neu.length) { this.schritte = neu; return true; }
      const s = this.schritte.map(x => ({ ...x }));
      for (const n of liste(ein.done)) if (s[n - 1]) s[n - 1].status = 'completed';
      if (ein.advance === true) {
        const jetzt = s.find(x => x.status === 'in_progress'); if (jetzt) jetzt.status = 'completed';
        const dann = s.find(x => x.status === 'pending'); if (dann) dann.status = 'in_progress';
      }
      const st = s[Number(ein.start) - 1];
      if (st) { for (const x of s) if (x.status === 'in_progress') x.status = 'pending'; st.status = 'in_progress'; }
      this.schritte = s; return true;
    }
    if (name === 'TodoWrite') { this.schritte = aus('todos'); return true; }
    if (name === 'TaskCreate') { const n = { text: str(ein.subject) || S('Aufgabe', 'Task'), status: 'pending' }; this.schritte = [...this.schritte, n]; this.neueTasks.set(id, n); return true; }
    if (name === 'TaskUpdate') {
      if (ein.status) this.schritte = this.schritte.filter(x => x.id !== String(ein.taskId) || ein.status !== 'deleted').map(x => x.id === String(ein.taskId) ? { ...x, status: ein.status } : x);
      return true;
    }
    return false;
  }

  // Das Werkzeug, auf dessen Freigabe Claude gerade wartet
  wartendes() { return this.offen.size ? this.offen.values().next().value : null; }
}

// Was die Claude-App über ihre Chats notiert (nur lesend): richtiger Titel, zuletzt geöffnet, archiviert
class AppChats {
  constructor(wurzel) { this.wurzel = wurzel; this.chats = new Map(); }
  lies(id, alle) {
    if (!id || !/^local_[0-9a-f-]+$/.test(id)) return null;
    let c = this.chats.get(id); if (!c) this.chats.set(id, c = { geprueft: 0, vom: 0, offen: 0 });
    if (Date.now() - c.geprueft < alle * 1000) return c;
    c.geprueft = Date.now();
    try {
      if (!c.datei || !fs.existsSync(c.datei)) c.datei = this.finde(id);
      if (!c.datei) return c;
      const vom = fs.statSync(c.datei).mtimeMs; if (vom === c.vom) return c;
      const o = parse(fs.readFileSync(c.datei, 'utf8')); if (!o) return c;
      c.vom = vom; c.titel = str(o.title); c.archiv = o.isArchived === true; if (o.lastFocusedAt > 0) c.offen = Number(o.lastFocusedAt);
    } catch { }
    return c;
  }
  finde(id) {
    for (const a of fs.readdirSync(this.wurzel)) for (const b of (() => { try { return fs.readdirSync(path.join(this.wurzel, a)); } catch { return []; } })()) {
      const p = path.join(this.wurzel, a, b, id + '.json'); if (fs.existsSync(p)) return p;
    }
    return null;
  }
}

const lebt = pid => { try { process.kill(pid, 0); return true; } catch (e) { return e.code === 'EPERM'; } };

class Beobachter {
  // vorne(aufgabe): Das Programm, in dem diese Sitzung läuft, ist gerade im Vordergrund
  constructor({ wurzel, appOrdner, merkDatei, vorne, alle }) {
    this.wurzel = wurzel; this.app = new AppChats(appOrdner); this.merkDatei = merkDatei; this.vorne = vorne; this.alle = alle;
    this.sitzungen = new Map(); this.ungelesen = new Map(); this.gemerkt = '';
    try { for (const a of JSON.parse(fs.readFileSync(merkDatei, 'utf8'))) if (a.id && Date.now() - a.ende < 3 * 864e5) this.ungelesen.set(a.id, a); } catch { }
  }

  gelesen(id) { if (id === null) this.ungelesen.clear(); else this.ungelesen.delete(id); this.merke(); }
  merke() {
    const t = JSON.stringify([...this.ungelesen.values()]); if (t === this.gemerkt) return; this.gemerkt = t;
    try { fs.writeFileSync(this.merkDatei, t, { mode: 0o600 }); } catch { }
  }

  findeVerlauf(id) {
    try {
      const w = path.join(this.wurzel, 'projects');
      return fs.readdirSync(w).map(d => path.join(w, d, id + '.jsonl')).filter(p => fs.existsSync(p))
        .sort((a, b) => fs.statSync(b).mtimeMs - fs.statSync(a).mtimeMs)[0] || null;
    } catch { return null; }
  }

  runde() {
    for (const s of this.sitzungen.values()) s.weg = true;
    const ordner = path.join(this.wurzel, 'sessions'); let dateien = [];
    try { dateien = fs.readdirSync(ordner).filter(f => f.endsWith('.json')); } catch { }
    for (const f of dateien) {
      let o = null; try { o = parse(fs.readFileSync(path.join(ordner, f), 'utf8')); } catch { }
      if (!o) { for (const s of this.sitzungen.values()) if (s.pid === parseInt(f, 10)) s.weg = false; continue; }      // wird gerade geschrieben: alten Stand behalten
      const id = str(o.sessionId), art = str(o.entrypoint) || '';
      if (!id || !/^[\w-]+$/.test(id) || (!this.alle && art.startsWith('sdk')) || !Number.isInteger(o.pid) || !lebt(o.pid)) continue;
      let z = this.sitzungen.get(id); if (!z) this.sitzungen.set(id, z = { id });
      Object.assign(z, { weg: false, pid: o.pid, hostId: str(o.hostSessionId), name: str(o.name), status: o.status, wartetAuf: o.waitingFor, statusAm: Number(o.statusUpdatedAt) || 0 });
    }
    for (const [id, s] of this.sitzungen) if (s.weg) this.sitzungen.delete(id);

    const aus = [];
    for (const s of this.sitzungen.values()) {
      const aktiv = s.status === 'busy' || s.status === 'waiting' || s.status === 'shell';
      if (!aktiv && !s.warAktiv) continue;
      if (!s.v) { const p = this.findeVerlauf(s.id); if (!p) continue; s.v = new Verlauf(p); }
      s.v.lies();
      if (aktiv) s.warAktiv = true;
      else {      // kurz warten: zwischen zwei Nachrichten springt der Status manchmal nur für einen Moment um
        if (Date.now() - s.statusAm < 1200) { aus.push(this.bild(s, 'arbeitet')); continue; }
        s.warAktiv = false;
        if (s.v.abgebrochen) continue;
        const ende = this.bild(s, s.v.fehler ? 'fehler' : 'fertig');
        aus.push({ ...ende, einmalig: true });
        this.ungelesen.set(s.id, { ...ende, ungelesen: true, ende: s.statusAm || ende.ende });
        continue;
      }
      // Der Status ist oft einen Moment schneller da als der Text, um den es geht
      const textFehlt = s.status === 'waiting' && !s.v.wartendes() && Date.now() - s.statusAm < 1500;
      aus.push(this.bild(s, s.status === 'waiting' && !textFehlt ? 'wartet' : 'arbeitet'));
    }
    this.ungelesene(aus);
    return aus;
  }

  // Fertiges bleibt stehen, bis es gesehen wurde: Chat in der Claude-App geöffnet oder das Terminal nach vorne geholt
  ungelesene(aus) {
    for (const a of [...this.ungelesen.values()]) {
      const c = this.app.lies(a.hostId, 1);
      const wieder = aus.some(x => x.id === a.id && !x.einmalig);
      const beendet = !a.hostId && !this.sitzungen.has(a.id);
      const gesehen = c && c.datei ? c.archiv || c.offen > a.ende || this.imBlick(a, c) : this.vorne(a);
      if (wieder || beendet || gesehen) this.ungelesen.delete(a.id); else aus.push(a);
    }
    this.merke();
  }

  // Claude ist vorne und dieser Chat war der zuletzt geöffnete
  imBlick(a, c) {
    if (!this.vorne(a)) return false;
    for (const x of this.app.chats.values()) if (x.offen > c.offen) return false;
    return true;
  }

  bild(s, zustand) {
    const v = s.v, a = { id: s.id, pid: s.pid, hostId: s.hostId, zustand, schritte: v.schritte, hintergrund: v.hintergrund.size, ende: Date.now(), beginn: v.beginn || s.statusAm, frage: false, detail: '' };
    const platzhalter = !s.name || s.name.startsWith('Local session') || /-[0-9a-f]{2}$/.test(s.name);
    const chat = this.app.lies(s.hostId, 5), t = chat && chat.titel && !chat.titel.startsWith('Local session') ? chat.titel : null;
    a.titel = t || (platzhalter ? Sprache.kurz(v.prompt, 60) : s.name) || s.name || 'Claude';
    if (zustand === 'wartet') {
      const o = v.wartendes(), name = o && o[0];
      a.warteArt = name === 'AskUserQuestion' ? S('Claude hat eine Frage', 'Claude has a question') : name === 'ExitPlanMode' ? S('Plan ist bereit', 'Plan is ready') : s.wartetAuf === 'permission prompt' ? S('Claude braucht deine Freigabe', 'Claude needs your approval') : S('Claude wartet auf dich', 'Claude is waiting for you');
      a.detail = o ? Sprache.kurz(o[1], 170) : S('Öffne die Sitzung, um weiterzumachen.', 'Open the session to continue.');
    } else if (zustand === 'arbeitet') a.detail = Sprache.kurz(v.aktion, 110) || S('Denkt nach', 'Thinking');
    else { const f = Sprache.fazit(v.letzterText); a.detail = f.text; a.frage = f.frage; if (zustand === 'fertig') a.kurz = Sprache.zwei(v.letzterText); }
    if (zustand === 'fertig' && !a.frage) a.schritte = a.schritte.map(x => x.status === 'in_progress' ? { ...x, status: 'completed' } : x);
    return a;
  }
}

module.exports = { Beobachter, Sprache, Verlauf };
