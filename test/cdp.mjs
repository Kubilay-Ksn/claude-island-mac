// node cdp.mjs shot <datei> | eval <js>
const [,, art, x] = process.argv; const l = await (await fetch('http://127.0.0.1:9333/json')).json();
const ws = new WebSocket(l.find(t => t.type === 'page').webSocketDebuggerUrl); let n = 0; const ruf = (method, params = {}) => new Promise(ok => { const id = ++n; const f = e => { const d = JSON.parse(e.data); if (d.id === id) { ws.removeEventListener('message', f); ok(d.result || d); } }; ws.addEventListener('message', f); ws.send(JSON.stringify({ id, method, params })); });
await new Promise(ok => ws.onopen = ok);
if (art === 'shot') { await ruf('Emulation.setDefaultBackgroundColorOverride', { color: { r: 0, g: 0, b: 0, a: 0 } }); const r = await ruf('Page.captureScreenshot', { format: 'png' }); (await import('fs')).writeFileSync(x, Buffer.from(r.data, 'base64')); }
else console.log(JSON.stringify((await ruf('Runtime.evaluate', { expression: x, returnByValue: true })).result?.value));
ws.close();
