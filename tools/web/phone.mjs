// A phone that nobody has to look at: an invisible Edge with an empty profile of its own, driven through its debugging port.
// It runs at full speed whether or not a window shows it, and it is a first visit every time (a browser that has been there
// before hides seconds of waiting: it has kept the graphics programs). Used by finish.mjs. GOA_BROWSER names another browser.
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const EDGE = process.env.GOA_BROWSER || 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe';
const PHONE = 'Mozilla/5.0 (Linux; Android 14; moto g) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36';
export const sleep = ms => new Promise(r => setTimeout(r, ms));

// runs in the page before anything else: which callbacks drew a picture, when, how long they took; long tasks
const SPY = `(() => {
  const F = window.__F = [], L = window.__L = []; let draws = 0;
  for (const k of ['drawElements', 'drawElementsInstanced', 'drawArrays', 'drawArraysInstanced']) {
    const o = WebGL2RenderingContext.prototype[k];
    WebGL2RenderingContext.prototype[k] = function (...a) { draws++; return o.apply(this, a); };
  }
  const watch = f => function (...a) { const d = draws, t = performance.now(); try { return f.apply(this, a); } finally { if (draws > d) F.push([t, performance.now() - t, draws - d]); } };
  const raf = window.requestAnimationFrame.bind(window), later = window.setTimeout.bind(window);
  window.requestAnimationFrame = f => raf(watch(f));
  window.setTimeout = (f, ms, ...a) => later(typeof f === 'function' ? watch(f) : f, ms, ...a);
  new PerformanceObserver(l => l.getEntries().forEach(e => L.push([Math.round(e.startTime), Math.round(e.duration)]))).observe({ type: 'longtask', buffered: true });
  window.__T = {}; const mark = k => { if (!__T[k]) __T[k] = Math.round(performance.now()); };
  const iv = setInterval(() => { const l = document.getElementById('loading'); if (window.unityInstance) mark('game'); if (l && l.classList.contains('done')) mark('leaving'); if (!l && document.body) { mark('title'); clearInterval(iv); } }, 20);
})()`;

// Windows sometimes holds on to a profile for a while after its browser is gone: what is still there a day later goes now
function sweep() {
  for (const name of fs.readdirSync(os.tmpdir())) {
    const dir = path.join(os.tmpdir(), name);
    try { if (name.startsWith('goa-phone-') && Date.now() - fs.statSync(dir).mtimeMs > 864e5) fs.rmSync(dir, { recursive: true, force: true }); } catch { }
  }
}

export async function open({ width = 412, height = 915, dpr = 2.625, mobile = true, profile = null, shots = '.' } = {}) {
  sweep();
  const dir = profile || fs.mkdtempSync(path.join(os.tmpdir(), 'goa-phone-')), portFile = path.join(dir, 'DevToolsActivePort');
  fs.rmSync(portFile, { force: true });      // from the visit before, with the same profile
  const child = spawn(EDGE, ['--headless=new', '--remote-debugging-port=0', `--user-data-dir=${dir}`, '--no-first-run', '--no-default-browser-check', '--disable-sync',
    '--disable-extensions', '--disable-component-update', '--disable-background-networking', '--mute-audio', '--hide-scrollbars', `--window-size=${width},${height}`, 'about:blank'], { stdio: 'ignore' });
  for (let i = 0; i < 100 && !(fs.existsSync(portFile) && fs.readFileSync(portFile, 'utf8').includes('\n')); i++) await sleep(100);
  const port = fs.readFileSync(portFile, 'utf8').split('\n')[0].trim();
  const page = (await (await fetch(`http://127.0.0.1:${port}/json/list`)).json()).find(t => t.type === 'page');
  const ws = new WebSocket(page.webSocketDebuggerUrl);
  await new Promise((ok, no) => { ws.onopen = ok; ws.onerror = no; });
  let id = 0; const waiting = new Map(), log = [], bad = [];
  ws.onmessage = m => {
    const d = JSON.parse(m.data);
    if (d.id) { const w = waiting.get(d.id); waiting.delete(d.id); d.error ? w.no(new Error(d.error.message)) : w.ok(d.result); return; }
    if (d.method === 'Runtime.consoleAPICalled') {
      const text = d.params.args.map(a => a.value ?? a.description ?? '').join(' '); log.push(text);
      if (d.params.type === 'error' || d.params.type === 'warning') bad.push(d.params.type + ': ' + text.slice(0, 300));
    }
    if (d.method === 'Runtime.exceptionThrown') bad.push('exception: ' + (d.params.exceptionDetails.exception?.description || d.params.exceptionDetails.text).slice(0, 400));
  };
  ws.onclose = () => { for (const w of waiting.values()) w.no(new Error('the browser is gone')); waiting.clear(); };
  const gone = new Promise(r => child.once('exit', r));
  const send = (method, params = {}) => new Promise((ok, no) => { waiting.set(++id, { ok, no }); ws.send(JSON.stringify({ id, method, params })); });
  await send('Page.enable'); await send('Runtime.enable');
  await send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: dpr, mobile });
  if (mobile) { await send('Emulation.setUserAgentOverride', { userAgent: PHONE, platform: 'Linux armv8l' }); await send('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }); }
  await send('Page.addScriptToEvaluateOnNewDocument', { source: SPY });
  const p = {
    log, bad, send, dir,
    async go(url) { await send('Page.navigate', { url }); await sleep(300); },
    async js(text) { const r = await send('Runtime.evaluate', { expression: text, awaitPromise: true, returnByValue: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result.value; },
    async tap(x, y, hold = 60) {
      const at = [{ x, y, id: 1 }];
      if (mobile) { await send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: at }); await sleep(hold); await send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] }); }
      else { await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 }); await sleep(hold); await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 }); }
    },
    /** A finger that goes from one spot to the next in equal times and is lifted while it still moves; naming the last spot twice holds it still first. */
    async drag(points, ms = 600, during = null) {
      const put = (type, x, y) => mobile ? send('Input.dispatchTouchEvent', { type: { down: 'touchStart', move: 'touchMove', up: 'touchEnd' }[type], touchPoints: type === 'up' ? [] : [{ x, y, id: 1 }] })
        : send('Input.dispatchMouseEvent', { type: { down: 'mousePressed', move: 'mouseMoved', up: 'mouseReleased' }[type], x, y, button: 'left', buttons: type === 'up' ? 0 : 1, clickCount: 1 });
      const at = u => { const i = Math.min(points.length - 2, Math.floor(u * (points.length - 1))), k = u * (points.length - 1) - i; return [0, 1].map(j => points[i][j] + (points[i + 1][j] - points[i][j]) * k); };
      await put('down', ...points[0]);
      const begin = Date.now(); let u = 0;
      while (u < 1) { await sleep(12); u = Math.min(1, (Date.now() - begin) / ms); await put('move', ...at(u)); if (during) await during(u); }
      await put('up', ...points[points.length - 1]);
    },
    async shot(name) { const r = await send('Page.captureScreenshot', { format: 'jpeg', quality: 82 }); fs.writeFileSync(path.join(shots, name + '.jpg'), Buffer.from(r.data, 'base64')); return name; },
    async until(text, max = 60000) { const end = Date.now() + max; while (Date.now() < end) { if (await p.js(text)) return true; await sleep(100); } return false; },
    async dev(command) { const n = log.length; await p.js(`unityInstance.SendMessage('GOA','Dev',${JSON.stringify(command)})`); for (let i = 0; i < 100; i++) { const a = log.slice(n).find(l => l.includes('[GOA dev]')); if (a) return a.replace('[GOA dev] ', '').trim(); await sleep(50); } return 'no answer'; },
    /** How evenly the pictures came between two moments, in ms since the page began. */
    async pace(from, to) {
      return p.js(`(() => { const f = __F.filter(x => x[0] >= ${from} && x[0] < ${to}); if (f.length < 3) return 'only ' + f.length + ' pictures';
        const q = (a, k) => a.slice().sort((x, y) => x - y)[Math.min(a.length - 1, Math.floor(a.length * k))].toFixed(1);
        const gap = f.slice(1).map((x, i) => x[0] - f[i][0]), work = f.map(x => x[1]);
        return (f.length / ((${to} - ${from}) / 1000)).toFixed(1) + ' a second; between two: median ' + q(gap, .5) + ', one in 100 ' + q(gap, .99) + ', worst ' + q(gap, 1) + ' ms; work: median ' + q(work, .5) + ', one in 100 ' + q(work, .99) + ', worst ' + q(work, 1) + ' ms; draws ' + q(f.map(x => x[2]), .5); })()`);
    },
    now: () => p.js('Math.round(performance.now())'),
    // closed the proper way, so that a profile keeps what a real browser would have kept
    async close() { try { await send('Browser.close'); } catch { } await Promise.race([gone, sleep(6000)]); child.kill(); await sleep(300); if (!profile) try { fs.rmSync(dir, { recursive: true, force: true, maxRetries: 5, retryDelay: 300 }); } catch { } },
  };
  return p;
}
