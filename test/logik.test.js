'use strict';
const test = require('node:test'), assert = require('node:assert'), fs = require('fs'), os = require('os'), path = require('path'), { spawn } = require('child_process');
const { Annahme, Eintrag, anfrageAus, antwortText, BEFEHL } = require('../mac/app/antwort'), { Beobachter, Sprache } = require('../mac/app/daten'), { programm, ausLsappinfo, Autostart } = require('../mac/app/umgebung');
const neu = () => fs.mkdtempSync(path.join(os.tmpdir(), 'insel-'));
const hook = (heim, ein) => new Promise(ok => { const p = spawn('sh', ['-c', BEFEHL], { env: { ...process.env, HOME: heim } }); let aus = ''; p.stdout.on('data', d => aus += d); p.on('close', code => ok({ code, aus })); p.stdin.end(JSON.stringify(ein)); ok.p = p; hook.letzter = p; });
const bash = { session_id: 's1', tool_name: 'Bash', tool_input: { command: 'rm -rf "größer" && echo ü' } };
const warte = async f => { for (let i = 0; i < 100; i++) { if (f()) return; await new Promise(r => setTimeout(r, 20)); } throw new Error('Zeit um'); };

test('Hook-Befehl: Ja, Nein, Auswahl, zu früh beendet, Island aus', async () => {
  const heim = neu(), ordner = path.join(heim, '.claude-island'); fs.mkdirSync(ordner);
  let r = await hook(heim, bash); assert.deepEqual(r, { code: 0, aus: '' });
  const a = new Annahme(ordner, () => { }); await warte(() => fs.existsSync(a.socket)); await warte(() => (fs.statSync(a.socket).mode & 0o777) === 0o600);
  let l = hook(heim, bash); await warte(() => a.offen.length); assert.equal(a.fuer('s1').text, bash.tool_input.command); a.antworte(a.fuer('s1'), true); r = await l;
  assert.deepEqual(JSON.parse(r.aus).hookSpecificOutput, { hookEventName: 'PermissionRequest', decision: { behavior: 'allow' } });
  l = hook(heim, bash); await warte(() => a.offen.length); a.antworte(a.fuer('s1'), false); r = await l; assert.equal(JSON.parse(r.aus).hookSpecificOutput.decision.behavior, 'deny');
  const f = { session_id: 's1', tool_name: 'AskUserQuestion', tool_input: { questions: [{ question: 'Farbe?', options: [{ label: 'Rot' }, { label: 'Blau' }] }] } };
  l = hook(heim, f); await warte(() => a.offen.length); a.antworte(a.fuer('s1'), true, 'Blau'); r = await l; assert.deepEqual(JSON.parse(r.aus).hookSpecificOutput.decision.updatedInput, { ...f.tool_input, answers: { 'Farbe?': 'Blau' } });
  l = hook(heim, bash); await warte(() => a.offen.length); a.verwerfe(a.fuer('s1')); r = await l; assert.deepEqual(r, { code: 0, aus: '' });
  l = hook(heim, { ...bash, tool_name: 'ExitPlanMode' }); r = await l; assert.equal(r.aus, '');
  // großer Auftrag
  l = hook(heim, { ...bash, tool_input: { command: 'x'.repeat(3e6) } }); await warte(() => a.offen.length); assert.equal(a.fuer('s1').ja, false); a.verwerfe(a.fuer('s1')); await l;
  a.schliesse();
});

test('settings.json: alles andere bleibt, kaputte Datei bleibt unberührt', () => {
  const d = path.join(neu(), 'settings.json'), alt = { model: 'opus', hooks: { Stop: [{ hooks: [{ type: 'command', command: 'x' }] }], PermissionRequest: [{ matcher: 'Bash', hooks: [{ type: 'command', command: 'fremd' }] }] } };
  fs.writeFileSync(d, JSON.stringify(alt)); Eintrag.setze(d, true); Eintrag.setze(d, true); assert(Eintrag.an(d));
  const o = JSON.parse(fs.readFileSync(d)); assert.equal(o.hooks.PermissionRequest.length, 2); assert.equal(o.model, 'opus');
  Eintrag.setze(d, false); assert(!Eintrag.an(d)); assert.deepEqual(JSON.parse(fs.readFileSync(d)), alt);
  fs.writeFileSync(d, '{ kaputt'); assert.throws(() => Eintrag.setze(d, true)); assert.equal(fs.readFileSync(d, 'utf8'), '{ kaputt');
  const leer = path.join(neu(), 'a', 'settings.json'); Eintrag.setze(leer, true); assert(Eintrag.an(leer));
  const ziel = path.join(neu(), 'echt.json'), link = path.join(neu(), 'settings.json'); fs.writeFileSync(ziel, '{}'); fs.symlinkSync(ziel, link); Eintrag.setze(link, true); assert(fs.lstatSync(link).isSymbolicLink()); assert(Eintrag.an(ziel));
});

test('Sitzung: arbeitet, wartet, fertig, ungelesen, gesehen', () => {
  const w = neu(), app = neu(), merk = path.join(neu(), 'm.json'); fs.mkdirSync(path.join(w, 'sessions')); fs.mkdirSync(path.join(w, 'projects/p'), { recursive: true });
  const sitz = (status, x) => fs.writeFileSync(path.join(w, 'sessions/1.json'), JSON.stringify({ pid: process.pid, sessionId: 'abc', status, statusUpdatedAt: Date.now() - 5000, entrypoint: 'cli', ...x }));
  const v = path.join(w, 'projects/p/abc.jsonl'), zeile = o => fs.appendFileSync(v, JSON.stringify(o) + '\n'); let vorne = false;
  const b = new Beobachter({ wurzel: w, appOrdner: app, merkDatei: merk, vorne: () => vorne });
  zeile({ type: 'user', timestamp: new Date(Date.now() - 60000).toISOString(), message: { content: 'Bau eine Seite' } });
  zeile({ type: 'assistant', message: { content: [{ type: 'tool_use', id: 't1', name: 'TodoWrite', input: { todos: [{ content: 'A', status: 'completed' }, { content: 'B', status: 'in_progress' }] } }, { type: 'tool_use', id: 't2', name: 'Bash', input: { command: 'ls' } }] } });
  sitz('busy'); let r = b.runde(); assert.equal(r[0].zustand, 'arbeitet'); assert.equal(r[0].titel, 'Bau eine Seite'); assert.equal(r[0].schritte.length, 2); assert.equal(r[0].detail, 'ls');
  sitz('waiting', { waitingFor: 'permission prompt' }); r = b.runde(); assert.equal(r[0].zustand, 'wartet'); assert.equal(r[0].warteArt, 'Claude braucht deine Freigabe');
  zeile({ type: 'user', message: { content: [{ type: 'tool_result', tool_use_id: 't2', content: 'ok' }] } }); zeile({ type: 'assistant', message: { content: [{ type: 'text', text: 'Die Seite steht. **Alles** gut.' }] } });
  sitz('idle'); r = b.runde(); assert.equal(r.filter(x => x.einmalig).length, 1); assert.equal(r[0].detail, 'Die Seite steht. Alles gut.'); assert(r.some(x => x.ungelesen));
  r = b.runde(); assert.equal(r.length, 1); assert(r[0].ungelesen); assert.equal(JSON.parse(fs.readFileSync(merk)).length, 1);
  vorne = true; assert.equal(b.runde().length, 0);
});

test('Sprache und Anfragen', () => {
  assert.deepEqual(Sprache.fazit('# Titel\nFertig.\n\nAlles gut? Soll ich weitermachen?'), { text: 'Soll ich weitermachen?', frage: true });
  assert.equal(anfrageAus({ session_id: 'x', tool_name: 'AskUserQuestion', tool_input: { questions: [{ question: 'a', multiSelect: true, options: [{ label: 'b' }] }] } }), null);
  assert.equal(JSON.parse(antwortText({ frage: null }, false)).hookSpecificOutput.decision.behavior, 'deny');
});

test('macOS-Ausgaben lesen', () => {
  assert.equal(programm('/Applications/iTerm.app/Contents/MacOS/iTerm2'), '/Applications/iTerm.app');
  assert.equal(programm('/Applications/Visual Studio Code.app/Contents/Frameworks/Code Helper.app/Contents/MacOS/Code Helper'), '/Applications/Visual Studio Code.app');
  assert.equal(programm('/bin/zsh'), null);
  assert.deepEqual(ausLsappinfo('"Finder" ASN:0x0-0x1d01d:\n    bundleID="com.apple.finder"\n    bundle path="/System/Library/CoreServices/Finder.app"\n'), { pfad: '/System/Library/CoreServices/Finder.app', id: 'com.apple.finder' });
  assert(Autostart.text('/Applications/A & B.app').includes('A &amp; B'));
});

test('Töne: gültige WAV-Datei, hörbar, ohne Übersteuern', () => {
  const { wav } = require('../mac/app/ton');
  for (const art of ['fertig', 'braucht']) { const b = wav(art); let max = 0; for (let i = 44; i < b.length; i += 2) max = Math.max(max, Math.abs(b.readInt16LE(i))); assert.equal(b.readUInt32LE(40), b.length - 44); assert.ok(max > 5000 && max < 32000); }
});
