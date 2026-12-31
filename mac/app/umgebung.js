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
const Autostart = {
  datei: () => path.join(os.homedir(), 'Library', 'LaunchAgents', 'studio.kskn.claude-island.plist'),
  an: () => fs.existsSync(Autostart.datei()),
  text: app => `<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>Label</key><string>studio.kskn.claude-island</string>
  <key>ProgramArguments</key><array><string>/usr/bin/open</string><string>-g</string><string>${app.replace(/&/g, '&amp;').replace(/</g, '&lt;')}</string></array>
  <key>RunAtLoad</key><true/>
</dict></plist>
`,
  setze(an, app) {
    const d = Autostart.datei();
    if (!an) { try { fs.unlinkSync(d); } catch { } return; }
    fs.mkdirSync(path.dirname(d), { recursive: true }); fs.writeFileSync(d, Autostart.text(app));
  }
};

module.exports = { Umgebung, Autostart, programm, ausLsappinfo };
