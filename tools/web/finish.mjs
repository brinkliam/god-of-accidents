// The last step of every web build, about two minutes:  node tools/web/finish.mjs [Builds/Web] [--check] [--add] [--visits=3]
// 1. It plays through the finished build on an invisible phone and an invisible computer and writes down which graphics
//    programs the game asks for: Build/Web.programs.json, which the page makes ready while the game is on its way.
// 2. It stamps the addresses of the game's files in index.html with what is in them. Their names never change and browsers may
//    keep them for an hour, so without the stamp somebody who comes back right after a release gets old and new files mixed.
// 3. It measures how long somebody who has never been there waits for the title, with the list and without.
// --check leaves out the first two; --add keeps what an earlier run through the same build has found (on a busy computer one run
// does not see everything); more visits give steadier numbers.
import crypto from 'node:crypto';
import fs from 'node:fs';
import http from 'node:http';
import path from 'node:path';
import zlib from 'node:zlib';
import { open, sleep } from './phone.mjs';

const root = path.resolve(process.argv.slice(2).find(a => !a.startsWith('--')) || 'Builds/Web'), check = process.argv.includes('--check'), add = process.argv.includes('--add');
const visits = +(process.argv.find(a => a.startsWith('--visits=')) || '--visits=1').split('=')[1];
const bookFile = path.join(root, 'Build', 'Web.programs.json');
const PHONE = { width: 412, height: 915, dpr: 2.625, mobile: true }, COMPUTER = { width: 1280, height: 720, dpr: 1, mobile: false };

// the same headers as web/vercel.json, so that the browser unpacks the files as it does on the real site
const TYPES = { '.html': 'text/html; charset=utf-8', '.js': 'application/javascript', '.json': 'application/json', '.jpg': 'image/jpeg' };
let withBook = false;
const server = http.createServer((q, a) => {
  const name = decodeURIComponent(q.url.split('?')[0]), file = path.join(root, name.endsWith('/') ? name + 'index.html' : name);
  if (!file.startsWith(root) || !fs.existsSync(file) || (!withBook && file === bookFile)) { a.writeHead(404); a.end(); return; }
  const packed = file.endsWith('.unityweb'), type = file.includes('.wasm') ? 'application/wasm' : file.includes('.framework.js') ? TYPES['.js'] : TYPES[path.extname(file)] || 'application/octet-stream';
  a.writeHead(200, { 'Content-Type': type, 'Content-Length': fs.statSync(file).size, 'Cache-Control': 'no-store', ...(packed ? { 'Content-Encoding': 'br' } : {}) });
  fs.createReadStream(file).pipe(a);
}).listen(0, '127.0.0.1');
await new Promise(r => server.once('listening', r));
const site = `http://127.0.0.1:${server.address().port}/`;

const LISTEN = `(() => {
  const G = WebGL2RenderingContext.prototype, P = window.__P = [], src = new WeakMap(), kind = new WeakMap(), parts = new WeakMap(); window.__X = [];
  const on = (k, f) => { const o = G[k]; G[k] = function (...a) { f(a); return o.apply(this, a); }; };
  const made = (k, f) => { const o = G[k]; G[k] = function (...a) { const r = o.apply(this, a); if (r) f(r, a); return r; }; };
  made('createShader', (s, a) => kind.set(s, a[0])); made('createProgram', q => parts.set(q, { v: '', f: '', at: [], ms: 0 }));
  on('shaderSource', a => src.set(a[0], a[1])); on('getExtension', a => __X.push(a[0]));
  on('attachShader', a => { parts.get(a[0])[kind.get(a[1]) === 35633 ? 'v' : 'f'] = src.get(a[1]); });
  on('bindAttribLocation', a => parts.get(a[0]).at.push([a[1], a[2]])); on('linkProgram', a => P.push(parts.get(a[0])));
  const o = G.getProgramParameter; G.getProgramParameter = function (q, k) { const t = performance.now(), r = o.call(this, q, k), i = parts.get(q); if (i) i.ms += performance.now() - t; return r; };
})()`;

/** Everything that looks different enough to need a program of its own. */
const TOUR = [1500, 'start sandbox 159', 3000, 'toy Barrels', 4000, 'toy Beehive', 2500, 'toy GoatGate', 2500, 'toy Laundry', 2000, 'toy MelonStall', 2000, 'toy ShopSign', 1500, 'toy ChapelBell', 2000,
  'miracle FrogRain 0 0', 4000, 'miracle CoinShower 0 0', 3000, 'miracle Tremor 0 0', 2000, 'miracle DanceFever 0 0', 2500, 'miracle ShootingStar 0 0', 3500, 'miracle Stampede 0 0', 2500,
  'lantern', 4000, 'weather Storm', 3500, 'weather Clear', 'cam 0 0 300 205 25', 1500, 'cam 4 4 14 205 30', 1500, 'skip 13', 2500, 'skip 516', 'weather Snow', 3500];

async function tour(what, name) {
  const p = await open(what);
  try {
    await p.send('Page.addScriptToEvaluateOnNewDocument', { source: LISTEN });
    await p.go(site + '?dev=1');
    if (!await p.until('window.__T && __T.title', 90000)) throw new Error(name + ': the title never came');
    const before = await p.js('__P.length');
    for (const t of TOUR) if (typeof t === 'number') await sleep(t); else await p.dev(t);
    const list = JSON.parse(await p.js('JSON.stringify(__P)')), asked = JSON.parse(await p.js('JSON.stringify(__X)'));
    console.log(`${name}: ${before} programs up to the title, ${list.length} in all; the game stood still for ${Math.round(list.reduce((s, x) => s + x.ms, 0))} ms`);
    for (const b of p.bad) if (!/Edge Adaptive Spatial Upsampling/.test(b)) { console.log('  complaint:', b); process.exitCode = 1; }
    if (list.length < 15) throw new Error(name + ': hardly any programs, something is wrong');
    return { list, asked };
  } finally { await p.close(); }
}

/**
 * The more things of one kind are drawn at a time, the bigger the program for them: in a computer's browser a new one is made for
 * every 32 more (on a phone there is one size for all). A tour meets only some of the sizes. The icons over people's heads are what
 * multiplies while somebody plays, right in the best moments, so the small programs get every size up to 256.
 */
function sizes(list) {
  const SIZE = /Array\[(\d+)(\s+)\]/g, kinds = new Map(), more = [];
  for (const x of list) {
    const n = +(x.v.match(/Array\[(\d+)\s+\]/) || [])[1]; if (!n) continue;     // (a size that can change has blanks behind it)
    const key = JSON.stringify([x.v.replace(SIZE, 'Array[]'), x.f, x.at]); kinds.set(key, (kinds.get(key) || new Map()).set(n, x));
  }
  if (![...kinds.values()].some(kind => kind.size > 1)) return more;     // one size for all: a phone
  for (const kind of kinds.values()) {
    const one = [...kind.values()][0]; if (one.v.length > 3000) continue;
    for (let n = 32; n <= 256; n += 32) if (!kind.has(n)) more.push({ ...one, ms: 0, v: one.v.replace(SIZE, (_, was, gap) => `Array[${String(n).padEnd(was.length + gap.length)}]`) });
  }
  return more;
}

async function visit(what, name) {
  const p = await open(what);
  try {
    await p.send('Page.addScriptToEvaluateOnNewDocument', { source: LISTEN });
    // an ordinary line at home: 30 Mbit/s
    await p.send('Network.enable'); await p.send('Network.emulateNetworkConditions', { offline: false, latency: 30, downloadThroughput: 30e6 / 8, uploadThroughput: 10e6 / 8 });
    await p.go(site); await p.until('window.__T && __T.title', 90000); await sleep(500);
    const t = JSON.parse(await p.js('JSON.stringify(__T)'));
    for (const b of p.bad) if (!/Edge Adaptive Spatial Upsampling/.test(b)) { console.log('  complaint:', b); process.exitCode = 1; }
    return t.leaving / 1000;
  } finally { await p.close(); }
}

function stamp() {
  const build = path.join(root, 'Build'), hash = crypto.createHash('sha256');
  for (const f of fs.readdirSync(build).sort()) hash.update(f).update(fs.readFileSync(path.join(build, f)));
  const v = hash.digest('hex').slice(0, 10), page = path.join(root, 'index.html'), text = fs.readFileSync(page, 'utf8');
  const stamped = text.replace(/(Build\/Web\.(?:data\.unityweb|framework\.js\.unityweb|wasm\.unityweb|loader\.js))(?:\?v=\w+)?"/g, `$1?v=${v}"`);
  if (stamped.split('?v=' + v).length !== 5) throw new Error('index.html does not name the four files as expected');
  fs.writeFileSync(page, stamped); console.log('stamped with', v);
}

try {
  if (!check) {
    const [phone, computer] = await Promise.all([tour(PHONE, 'phone'), tour(COMPUTER, 'computer')]);
    if (add && fs.existsSync(bookFile)) {
      const old = JSON.parse(fs.readFileSync(bookFile, 'utf8')), had = p => ({ v: old.texts[p[0]], f: old.texts[p[1]], at: p[2], ms: 0 });
      phone.list.push(...old.programs.filter(p => p[3] & 1).map(had)); computer.list.push(...old.programs.filter(p => p[3] & 2).map(had));
    }
    for (const t of [phone, computer]) { const more = sizes(t.list); if (more.length) console.log(`${more.length} more sizes of what multiplies while somebody plays`); t.list.push(...more); }
    const texts = [], numbers = new Map(), number = t => { if (!numbers.has(t)) { numbers.set(t, texts.length); texts.push(t); } return numbers.get(t); };
    const programs = new Map();
    for (const [who, { list }] of [[1, phone], [2, computer]])
      for (const x of list) { const k = JSON.stringify([number(x.v), number(x.f), x.at]); programs.set(k, (programs.get(k) || 0) | who); }
    // what the game switches on depends on the device: everything it would ask for, not only what this computer has
    const framework = zlib.brotliDecompressSync(fs.readFileSync(path.join(root, 'Build', 'Web.framework.js.unityweb'))).toString();
    const known = JSON.parse(framework.match(/supportedExtensions\s*=\s*(\[[^\]]*\])/)[1].replace(/'/g, '"')).filter(e => !/lose_context|debug/.test(e));
    const extensions = [...new Set([...phone.asked, ...computer.asked, ...known])];
    fs.writeFileSync(bookFile, JSON.stringify({ extensions, programs: [...programs].map(([k, who]) => [...JSON.parse(k), who]), texts }));
    console.log(`${programs.size} programs, ${texts.length} texts, ${extensions.length} extensions: ${path.basename(bookFile)}, ${Math.round(fs.statSync(bookFile).size / 1024)} KB (${Math.round(zlib.brotliCompressSync(fs.readFileSync(bookFile)).length / 1024)} KB on the way)`);
    stamp();
  }
  console.log('a first visit, 30 Mbit/s, the title after:');
  for (const [what, name] of [[PHONE, 'phone'], [COMPUTER, 'computer']]) {
    const without = [], withIt = [];
    for (let i = 0; i < visits; i++) { withBook = false; without.push(await visit(what, name)); withBook = true; withIt.push(await visit(what, name)); }
    const list = a => a.map(x => x.toFixed(1)).join(', '), middle = a => a.slice().sort((x, y) => x - y)[a.length >> 1];
    console.log(`  ${name}: ${list(without)} s without the list; ${list(withIt)} s with it: ${(middle(without) - middle(withIt)).toFixed(1)} s sooner`);
  }
} finally { server.close(); }
