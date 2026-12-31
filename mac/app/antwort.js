'use strict';
// Direkt in der Island antworten. Claude Code ruft bei jeder Rückfrage den eingetragenen PermissionRequest-Hook auf. Der reicht die
// Anfrage mit dem in macOS eingebauten curl über einen lokalen Socket (nur für diesen Benutzer) an die Island und gibt deren Antwort
// an Claude zurück. Ohne Island oder ohne Antwort: keine Ausgabe, dann gilt wie immer nur der Dialog in Claude.
const fs = require('fs'), http = require('http'), path = require('path');
const { S } = require('./wort');

const KENNUNG = '.claude-island/antwort.sock';
const BEFEHL = `/usr/bin/curl -q -s --noproxy island --connect-timeout 1 --max-time 590 --unix-socket "$HOME/${KENNUNG}" -H 'Content-Type: application/json' -H 'Expect:' --data-binary @- http://island/frage 2>/dev/null || true`;

// null = in der Island nicht sinnvoll zu beantworten (Pläne, Mehrfachauswahl, mehrere Fragen)
function anfrageAus(o) {
  const ein = o && o.tool_input, w = (o && o.tool_name) || '';
  if (!o || typeof o.session_id !== 'string' || !ein || typeof ein !== 'object' || w === 'ExitPlanMode') return null;
  const a = { sitzung: o.session_id, werkzeug: w, ein, optionen: [], ja: true, seit: Date.now(), frage: null };
  if (w === 'AskUserQuestion') {
    const f = Array.isArray(ein.questions) ? ein.questions : [];
    if (f.length !== 1 || !f[0] || f[0].multiSelect === true) return null;
    a.frage = a.text = f[0].question;
    a.optionen = (Array.isArray(f[0].options) ? f[0].options : []).filter(x => x && typeof x.label === 'string').map(x => ({ text: x.label, erklaerung: typeof x.description === 'string' ? x.description : '' }));
    // Mehr als vier passen nicht: dann lieber gar nicht als unvollständig anbieten
    return typeof a.frage === 'string' && a.optionen.length > 0 && a.optionen.length <= 4 ? a : null;
  }
  // Bei Freigaben immer zeigen, was wirklich passiert, nicht nur Claudes eigene Beschreibung
  if (w === 'Bash') a.text = ein.command;
  else if (w === 'Edit' || w === 'Write') a.text = (w === 'Edit' ? S('Datei ändern: ', 'Edit file: ') : S('Datei schreiben: ', 'Write file: ')) + ein.file_path;
  else if (w === 'WebFetch') a.text = S('Webseite lesen: ', 'Read web page: ') + ein.url;
  if (typeof a.text !== 'string' || !a.text) a.text = w + ' ' + JSON.stringify(ein);
  a.text = a.text.trim();
  a.ja = a.text.length <= 260 && a.text.split('\n').length <= 5;
  return a;
}

function antwortText(a, ja, wahl) {
  const d = { behavior: ja ? 'allow' : 'deny' };
  if (!ja) d.message = 'Der Nutzer hat das in der Claude Island abgelehnt.';
  else if (a.frage !== null) d.updatedInput = { ...a.ein, answers: { [a.frage]: wahl } };
  return JSON.stringify({ hookSpecificOutput: { hookEventName: 'PermissionRequest', decision: d } });
}

class Annahme {
  constructor(ordner, geaendert) {
    this.offen = []; this.nr = 0; this.geaendert = geaendert; this.socket = path.join(ordner, 'antwort.sock');
    this.server = http.createServer((q, r) => this.bediene(q, r));
    this.server.requestTimeout = 0;
    this.server.on('error', () => { });
    try { fs.unlinkSync(this.socket); } catch { }
    this.server.listen(this.socket, () => { try { fs.chmodSync(this.socket, 0o600); } catch { } });
  }
  bediene(q, r) {
    const teile = []; let n = 0;
    q.on('data', b => { n += b.length; if (n > 64e6) q.destroy(); else teile.push(b); });
    q.on('error', () => { });
    q.on('end', () => {
      let a = null; try { a = anfrageAus(JSON.parse(Buffer.concat(teile).toString('utf8'))); } catch { }
      if (!a) { r.writeHead(204).end(); return; }
      a.nr = ++this.nr; a.leitung = r; this.offen.push(a);
      r.on('close', () => { if (this.entferne(a)) this.geaendert(); });      // Hook ist weg, zum Beispiel weil schon in Claude beantwortet
      this.geaendert();
    });
  }
  entferne(a) { const i = this.offen.indexOf(a); if (i < 0) return false; this.offen.splice(i, 1); return true; }
  fuer(sitzung) { return this.offen.find(a => a.sitzung === sitzung) || null; }
  nummer(nr) { return this.offen.find(a => a.nr === nr) || null; }
  antworte(a, ja, wahl) {
    if (!this.entferne(a)) return false;
    a.leitung.writeHead(200, { 'Content-Type': 'application/json' }).end(antwortText(a, ja, wahl)); return true;
  }
  verwerfe(a) { if (this.entferne(a)) a.leitung.writeHead(204).end(); }
  schliesse() { for (const a of [...this.offen]) this.verwerfe(a); this.server.close(); try { fs.unlinkSync(this.socket); } catch { } }
}

// ---------- Eintrag in ~/.claude/settings.json ----------
const Eintrag = {
  lies(datei) {
    if (!fs.existsSync(datei)) return {};
    const o = JSON.parse(fs.readFileSync(datei, 'utf8').replace(/^\uFEFF/, '') || '{}');
    if (!o || typeof o !== 'object' || Array.isArray(o)) throw new Error('settings.json hat ein unerwartetes Format');
    return o;
  },
  unser: h => h && typeof h.command === 'string' && h.command.includes(KENNUNG),
  an(datei) { try { const l = (Eintrag.lies(datei).hooks || {}).PermissionRequest; return Array.isArray(l) && l.some(g => g && Array.isArray(g.hooks) && g.hooks.some(Eintrag.unser)); } catch { return false; } },
  // Wirft bei kaputter Datei, statt sie zu überschreiben. Alle anderen Einstellungen und Hooks bleiben, wie sie sind.
  setze(datei, an) {
    const o = Eintrag.lies(datei), hooks = o.hooks === undefined ? {} : o.hooks;
    if (!hooks || typeof hooks !== 'object' || Array.isArray(hooks) || (hooks.PermissionRequest !== undefined && !Array.isArray(hooks.PermissionRequest))) throw new Error('hooks in settings.json hat ein unerwartetes Format');
    let l = (hooks.PermissionRequest || []).map(g => g && Array.isArray(g.hooks) && g.hooks.some(Eintrag.unser) ? { ...g, hooks: g.hooks.filter(h => !Eintrag.unser(h)) } : g).filter(g => !(g && Array.isArray(g.hooks) && !g.hooks.length));
    if (an) l = [...l, { hooks: [{ type: 'command', command: BEFEHL, timeout: 600 }] }];
    const neu = { ...hooks }; if (l.length) neu.PermissionRequest = l; else delete neu.PermissionRequest;
    if (Object.keys(neu).length) o.hooks = neu; else delete o.hooks;
    let ziel = datei; try { ziel = fs.realpathSync(datei); } catch { }
    fs.mkdirSync(path.dirname(ziel), { recursive: true });
    let rechte = 0o600;
    if (fs.existsSync(ziel)) { rechte = fs.statSync(ziel).mode & 0o777; fs.copyFileSync(ziel, ziel + '.vor-claude-island'); }
    const tmp = ziel + '.island-' + process.pid;
    fs.writeFileSync(tmp, JSON.stringify(o, null, 2) + '\n', { mode: rechte }); fs.renameSync(tmp, ziel);
  }
};

module.exports = { Annahme, Eintrag, anfrageAus, antwortText, BEFEHL };
