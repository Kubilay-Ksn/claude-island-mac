'use strict';
// Alles, was macOS betrifft und keine Sonderrechte braucht: Welches Programm ist vorne, in welchem läuft eine Sitzung, Autostart.
const { execFile } = require('child_process'), fs = require('fs'), path = require('path'), os = require('os');

const ruf = (p, a) => new Promise(ok => execFile(p, a, { timeout: 3000 }, (f, aus) => ok(f ? '' : String(aus))));

// "/Applications/iTerm.app/Contents/MacOS/iTerm2" wird zu "/Applications/iTerm.app" (das äußerste Programm zählt, z. B. bei VS Code)
const programm = pfad => { const m = /^(\/.*?\.app)(\/|$)/.exec(pfad || ''); return m ? m[1] : null; };

function ausLsappinfo(t) {
  const m = /bundle ?path"?\s*=\s*"([^"]+)"/i.exec(t), i = /bundle(?:ID|identifier)"?\s*=\s*"([^"]+)"/i.exec(t);
  return m || i ? { pfad: m ? m[1] : null, id: i ? i[1] : null } : null;
}

class Umgebung {
  constructor() { this.vorderes = null; this.heim = new Map(); this.laeuft = false; }
  async schaue() {
    if (this.laeuft || process.platform !== 'darwin') return;
    this.laeuft = true;
    try { this.vorderes = ausLsappinfo(await ruf('/bin/sh', ['-c', '/usr/bin/lsappinfo info "$(/usr/bin/lsappinfo front)"'])); } finally { this.laeuft = false; }
  }
  // Geht vom Claude-Prozess aus die Eltern hoch, bis ein Programm kommt. null = keins gefunden (z. B. tmux, ssh)
  async heimat(pid) {
    if (this.heim.has(pid)) return this.heim.get(pid);
    this.heim.set(pid, null); let p = pid, gefunden = null;
    for (let i = 0; i < 12 && p > 1; i++) {
      const m = /^\s*(\d+)\s+(.*)$/m.exec(await ruf('/bin/ps', ['-o', 'ppid=,comm=', '-p', String(p)])); if (!m) break;
      gefunden = programm(m[2].trim()); if (gefunden && !/\/(claude|node)\.app$/.test(gefunden)) break;
      gefunden = null; p = Number(m[1]);
    }
    this.heim.set(pid, gefunden); return gefunden;
  }
  claudeVorne() { const v = this.vorderes; return !!v && (v.id === 'com.anthropic.claudefordesktop' || /\/Claude\.app$/.test(v.pfad || '')); }
  vorne(a) {
    if (a.hostId) return this.claudeVorne();
    const h = this.heim.get(a.pid); return !!h && !!this.vorderes && this.vorderes.pfad === h;
  }
  async oeffne(a) {
    if (a.hostId && /^local_[0-9a-f-]+$/.test(a.hostId)) { await ruf('/usr/bin/open', ['claude://claude.ai/epitaxy/' + a.hostId]); return; }
    const h = await this.heimat(a.pid); if (h) await ruf('/usr/bin/open', [h]);
  }
}

// Autostart über einen LaunchAgent: funktioniert auch ohne Apple-Entwicklerkonto
// Zwei Arten: „anmelden“ öffnet die Island nach jedem Neustart, „claude“ lässt waechter.sh auf den Start von Claude warten
const xml = t => t.replace(/&/g, '&amp;').replace(/</g, '&lt;'), MARKE = 'studio.kskn.claude-island', startdienst = (...a) => ruf('/bin/launchctl', a);
const Autostart = {
  datei: () => path.join(os.homedir(), 'Library', 'LaunchAgents', MARKE + '.plist'),
  art() { try { return fs.readFileSync(Autostart.datei(), 'utf8').includes('waechter.sh') ? 'claude' : 'anmelden'; } catch { return null; } },
  text: (art, app, claude) => `<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>Label</key><string>${MARKE}</string>
  <key>ProgramArguments</key><array>${(art === 'claude' ? ['/bin/bash', app + '/Contents/Resources/app/waechter.sh', claude] : ['/usr/bin/open', '-g', app]).map(t => `<string>${xml(t)}</string>`).join('')}</array>
  <key>RunAtLoad</key><true/>${art === 'claude' ? '\n  <key>KeepAlive</key><true/><key>ProcessType</key><string>Background</string>' : ''}
</dict></plist>
`,
  async setze(art, app, claude) {
    const d = Autostart.datei(), ich = `gui/${process.getuid()}`, war = Autostart.art();
    if (!art) { try { fs.unlinkSync(d); } catch { } } else { fs.mkdirSync(path.dirname(d), { recursive: true }); fs.writeFileSync(d, Autostart.text(art, app, claude)); }
    if (war === 'claude') await startdienst('bootout', `${ich}/${MARKE}`);
    if (art === 'claude') { await startdienst('bootstrap', ich, d); await startdienst('kickstart', `${ich}/${MARKE}`); }
  },
  // Läuft der Wächter mit dem richtigen Pfad? Sonst neu eintragen
  async pruefe(app, claude) {
    if (Autostart.art() !== 'claude') return;
    if (fs.readFileSync(Autostart.datei(), 'utf8') !== Autostart.text('claude', app, claude) || !await startdienst('print', `gui/${process.getuid()}/${MARKE}`)) await Autostart.setze('claude', app, claude);
  }
};

// Läuft Claude gerade, als App oder im Terminal? War es da und ist seit 8 Sekunden ganz weg, darf auch die Island gehen.
class Mitlauf {
  constructor(claude) { this.ordner = path.join(claude, 'sessions'); this.gesehen = false; this.wegSeit = 0; }
  terminal() {
    try {
      return fs.readdirSync(this.ordner).some(f => {
        const p = parseInt(f, 10); if (!(p > 0) || !f.endsWith('.json')) return false;
        try { if (!/"entrypoint" *: *"(cli|claude-vscode)"/.test(fs.readFileSync(path.join(this.ordner, f), 'utf8'))) return false; } catch { return true; }      // wird gerade geschrieben
        try { process.kill(p, 0); return true; } catch (e) { return e.code === 'EPERM'; }
      });
    } catch { return false; }
  }
  async zu() {
    const da = this.terminal() || !!await ruf('/usr/bin/pgrep', ['-x', 'Claude']); if (da) { this.gesehen = true; this.wegSeit = 0; return false; }
    if (!this.gesehen) return false; this.wegSeit = this.wegSeit || Date.now(); return Date.now() - this.wegSeit > 8000;
  }
}

module.exports = { Umgebung, Autostart, Mitlauf, programm, ausLsappinfo };
