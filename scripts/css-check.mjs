// What the CSS of a page costs and whether a change to the CSS changes anything a browser computes. No packages: node and a headless Chromium.
//
//   node scripts/css-check.mjs cost    <url> <sid> [--app <cookie>] [--pages /,/x]     packed CSS per page (br) and the parts of kit.css that no element of the page matches
//   node scripts/css-check.mjs compare <urlA> <urlB> <sid> [--app <cookie>] [...]     computed style of every element (and ::before/::after) at 390, 900 and 1440 px, light and dark: A against B (--widths, --schemes)
//   node scripts/css-check.mjs live    <urlA> <urlB> <sid> [...]                      what a script brings (a dialog, a tab changed in place, a row loaded later): A against B, and in B every part is styled before its first frame
//   node scripts/css-check.mjs order   <url> <sid> [--app <cookie>] [...]             where the order of two rules decides and one of the two is in a part linked on use: it would beat (or lose to) the other now
//
// The url is one of a running app (scripts/css-app.sh), <sid> the value of its session cookie. Pages default to the start app's walkthrough list. BROWSER names the Chromium.
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import http from 'node:http';
import os from 'node:os';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const argv = process.argv.slice(2);
const opt = (name, fallback) => { const i = argv.indexOf(name); if (i < 0) return fallback; const v = argv[i + 1]; argv.splice(i, 2); return v; };
const cookieName = opt('--app', 'startapp') + '_sid';
const only = opt('--pages', null);
const widths = opt('--widths', '390,900,1440').split(',').map(Number);
const schemes = opt('--schemes', 'light,dark').split(',');
const flag = (name) => { const i = argv.indexOf(name); if (i >= 0) argv.splice(i, 1); return i >= 0; };
const all = flag('--all');      // compare: every listed page, not one of each kind
const [mode, ...args] = argv;

const ITEM = '00000000-0000-7000-8000-000000000001';
const listed = ['/', ...fs.readFileSync(path.join(root, 'samples/StartApp/walkthrough-pages.txt'), 'utf8').split('\n')
  .map((l) => l.trim()).filter((l) => l.startsWith('/') && !l.includes('notifications/toast') && !l.includes('notifications/panel') && !l.includes('activities/tray'))
  .map((l) => l.replace(/\{\{[^}]*sk_items[^}]*\}\}/, ITEM))];
// compare reads every element twelve times: the list, the new entry, the account, every page of the catalogue, and one page of each other kind
const compared = listed.filter((p) => p.startsWith('/base/catalog') || ['/', '/items/new', '/account', `/items/${ITEM}`, `/items/${ITEM}/edit`, '/timeline', '/files', '/files?view=grid', '/settings/appearance', '/people', '/settings/ai-tools', '/notifications'].includes(p));
// live: the pages of the app and the groups of the catalogue, where the triggers are (dialogs, tabs changed in place, lists that load more, menus)
const lively = ['/', '/files', `/items/${ITEM}`, '/items/new', '/timeline', '/notifications', '/settings/appearance', '/people', '/base/catalog', ...['actions', 'calendar', 'charts', 'choose-and-tidy', 'dialogs', 'forms', 'frame', 'lists', 'media', 'messages', 'parts-with-script', 'records-and-totals', 'updates', 'building-blocks'].map((g) => '/base/catalog?group=' + g)];
const pages = only ? only.split(',') : mode === 'live' && !all ? lively : mode === 'compare' && !all ? compared : mode === 'compare' || mode === 'order' ? [...new Set([...listed, ...lively])] : listed;

// ---- the parts, as kit.parts names them ----
const ui = path.join(root, 'src/Base.Ui');
const parts = fs.readFileSync(path.join(ui, 'Styles/kit.parts'), 'utf8').split('\n').map((l) => l.trim()).filter((l) => l && !l.startsWith('#'))
  .map((l) => { const [file, on, ...anchors] = l.split(/\s+/); return { file, linked: on === 'on', anchors }; });

// ---- plain http, so the bytes counted are the bytes on the wire ----
function get(url, sid, accept = 'br') {
  return new Promise((resolve, reject) => {
    http.get(url, { headers: { Cookie: `${cookieName}=${sid}`, 'Accept-Encoding': accept, Accept: 'text/html,*/*' } }, (res) => {
      const chunks = [];
      res.on('data', (c) => chunks.push(c));
      res.on('end', () => resolve({ status: res.statusCode, headers: res.headers, body: Buffer.concat(chunks) }));
    }).on('error', reject);
  });
}
const plain = (r) => (r.headers['content-encoding'] === 'br' ? zlib.brotliDecompressSync(r.body) : r.body).toString('utf8');

// ---- a headless Chromium over its own protocol ----
async function browser() {
  const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'css-check-'));
  const child = spawn(process.env.BROWSER || 'chromium', ['--headless=new', '--no-sandbox', '--disable-gpu', '--hide-scrollbars', '--remote-debugging-port=0', `--user-data-dir=${profile}`, 'about:blank'], { stdio: ['ignore', 'ignore', 'pipe'] });
  const address = await new Promise((resolve, reject) => { let s = ''; child.stderr.on('data', (x) => { s += x; const m = s.match(/ws:\/\/\S+/); if (m) resolve(m[0]); }); child.on('exit', () => reject(new Error('Chromium ended: ' + s))); });
  const port = new URL(address).port;
  const target = await (await fetch(`http://127.0.0.1:${port}/json/new?about:blank`, { method: 'PUT' })).json();
  const socket = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((r) => { socket.onopen = r; });
  let id = 0; const waiting = new Map(); const events = new Map();
  socket.onmessage = (e) => { const m = JSON.parse(e.data); if (m.id) { waiting.get(m.id)?.(m); waiting.delete(m.id); } else events.get(m.method)?.(m.params); };
  const send = (method, params = {}) => new Promise((resolve, reject) => { const n = ++id; waiting.set(n, (m) => (m.error ? reject(new Error(method + ': ' + m.error.message)) : resolve(m.result))); socket.send(JSON.stringify({ id: n, method, params })); });
  const once = (method, ms) => new Promise((resolve) => { const t = setTimeout(resolve, ms); events.set(method, (p) => { clearTimeout(t); events.delete(method); resolve(p); }); });
  await send('Page.enable'); await send('Network.enable');
  return {
    send,
    async cookie(url, sid) { await send('Network.setCookie', { name: cookieName, value: sid, url }); },
    async look(width, scheme) {
      await send('Emulation.setDeviceMetricsOverride', { width, height: 900, deviceScaleFactor: 1, mobile: false });
      await send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: scheme }, { name: 'prefers-reduced-motion', value: 'reduce' }] });
    },
    async open(url) {
      const loaded = once('Page.loadEventFired', 15000);
      await send('Page.navigate', { url });
      await loaded;
    },
    async run(fn, ...a) {
      const r = await send('Runtime.evaluate', { expression: `(${fn})(...${JSON.stringify(a)})`, returnByValue: true, awaitPromise: true });
      if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text);
      return r.result.value;
    },
    async close() { socket.close(); child.kill('SIGTERM'); await new Promise((r) => { if (child.exitCode !== null) r(); else child.once('exit', r); }); fs.rmSync(profile, { recursive: true, force: true, maxRetries: 5 }); },
  };
}

// runs in the page: fonts there, parts that arrive later there, nothing moving any more
async function settle() {
  await document.fonts.ready;
  // every picture there, also one the page loads only when it is scrolled to: a picture that comes late changes the height of its row
  for (const img of document.images) img.loading = 'eager';
  await Promise.all([...document.images].map((img) => img.complete ? 0 : new Promise((r) => { img.onload = img.onerror = r; setTimeout(r, 4000); })));
  // a picture that fades in (MediaPicture.js) is unseen for a moment: the same page read twice differs, so wait until none is on its way
  for (let i = 0; i < 40 && document.querySelector('img.coming, img.fading'); i++) await new Promise((r) => setTimeout(r, 100));
  let last = -1;
  for (let i = 0; i < 20; i++) {
    await new Promise((r) => setTimeout(r, 150));
    const now = document.getElementsByTagName('*').length + document.styleSheets.length * 100000;
    if (now === last) break;
    last = now;
  }
  // everything laid out anew: a percentage margin inside a query container was seen to keep a size of an earlier layout, on either side
  const root = document.documentElement; root.style.display = 'none'; void root.offsetHeight; root.style.display = ''; void root.offsetHeight;
  for (const a of document.getAnimations()) { try { a.finish(); } catch { a.pause(); a.currentTime = 0; } }
  document.activeElement?.blur?.();
  scrollTo(0, 0);
  await new Promise((r) => setTimeout(r, 50));
}

// runs in the page: one line per element and pseudo-element: where it is, and every computed value (hashed: only a page that differs is read in full, the values of a big page are tens of megabytes)
function dump(full) {
  const hash = (values) => { let h = 2166136261, g = 5381; const text = JSON.stringify(values); for (let i = 0; i < text.length; i++) { const c = text.charCodeAt(i); h = Math.imul(h ^ c, 16777619); g = (Math.imul(g, 33) + c) | 0; } return `${h >>> 0}.${g >>> 0}`; };
  const where = (el) => { const p = []; for (; el && el.nodeType === 1 && p.length < 6; el = el.parentElement) p.unshift(el.localName + (el.getAttribute('class') ? '.' + el.getAttribute('class').trim().replace(/\s+/g, '.') : '') + (el.parentElement ? `:${[...el.parentElement.children].indexOf(el)}` : '')); return p.join('>'); };
  const out = [];
  // the custom properties are left out: they are the tokens (only what uses them is seen) and reading hundreds of them per element takes half a minute on the catalogue
  const names = [...getComputedStyle(document.documentElement)].filter((n) => !n.startsWith('--'));
  for (const el of [document.documentElement, ...document.documentElement.querySelectorAll('*')]) {
    if (el.localName === 'head' || el.closest('head')) continue;
    for (const pseudo of [null, '::before', '::after']) {
      const s = getComputedStyle(el, pseudo);
      if (pseudo && (s.content === 'none' || s.content === 'normal')) continue;
      const values = {};
      for (const name of names) values[name] = s.getPropertyValue(name).replace(/http:\/\/127\.0\.0\.1:\d+/g, '').replace(/\/a\/[0-9a-f]{16}\//g, '/a/');
      out.push([where(el) + (pseudo || ''), full ? values : hash(values)]);
    }
  }
  return out;
}

async function cost(url, sid) {
  const b = await browser();
  await b.cookie(url, sid);
  await b.look(390, 'light');
  const sources = Object.fromEntries(parts.map((p) => [p.file, fs.readFileSync(path.join(ui, p.file), 'utf8')]));
  const sizes = new Map(); const unusedCount = new Map(); let shown = 0;
  console.log('packed CSS per page (bytes, br) | files | parts of kit.parts inside kit.css that match nothing there');
  for (const p of pages) {
    const page = await get(url + p, sid, 'identity');
    if (page.status !== 200) { console.log(`${p}  status ${page.status}`); continue; }
    const links = [...plain(page).matchAll(/<link rel="stylesheet" href="([^"]+)"(?![^>]*media="print")/g)].map((m) => m[1]);
    let total = 0;
    for (const l of links) { if (!sizes.has(l)) sizes.set(l, (await get(url + l, sid)).body.length); total += sizes.get(l); }
    await b.open(url + p); await b.run(settle);
    const used = await b.run(usedParts, sources);
    const unused = parts.filter((x) => !x.linked && !used.includes(x.file)).map((x) => x.file);
    for (const u of unused) unusedCount.set(u, (unusedCount.get(u) || 0) + 1);
    shown++;
    console.log(`${p}  ${total}  ${links.length}  ${unused.length}`);
  }
  console.log(`\npart files inside kit.css: packed size alone (br), pages (of ${shown}) where nothing of it matches`);
  const rows = parts.filter((x) => !x.linked).map((x) => [zlib.brotliCompressSync(sources[x.file].replace(/\/\*[\s\S]*?\*\//g, '')).length, unusedCount.get(x.file) || 0, x.file]);
  for (const [bytes, unused, file] of rows.sort((a, c) => c[0] * c[1] - a[0] * a[1])) console.log(`${String(bytes).padStart(6)} ${String(unused).padStart(3)}  ${file}`);
  await b.close();
}

// runs in the page: the source files of which at least one rule matches an element (states left out of the question)
function usedParts(sources) {
  const bare = (s) => s.replace(/::?(before|after|placeholder|marker|backdrop|selection|-webkit-[\w-]+|file-selector-button|details-content|view-transition[\w-]*(\([^)]*\))?)/g, '')
    .replace(/:(hover|focus-visible|focus-within|focus|active|checked|disabled|target|popover-open|open|indeterminate|invalid|user-invalid|placeholder-shown|autofill)\b/g, '') || '*';
  const used = [];
  for (const [file, text] of Object.entries(sources)) {
    const sheet = new CSSStyleSheet(); sheet.replaceSync(text);
    const walk = (rules, parent) => [...rules].some((r) => {
      if (r.selectorText !== undefined) {
        const sel = parent ? r.selectorText.replace(/&/g, `:is(${parent})`) : r.selectorText;
        try { if (document.querySelector(bare(sel))) return true; } catch { /* a selector this cannot ask about */ }
        return r.cssRules?.length ? walk(r.cssRules, sel) : false;
      }
      return r.cssRules ? walk(r.cssRules, parent) : false;
    });
    if (walk(sheet.cssRules)) used.push(file);
  }
  return used;
}

async function compare(urlA, urlB, sid) {
  const b = await browser();
  await b.cookie(urlA, sid); await b.cookie(urlB, sid);
  let elements = 0, different = 0, looks = 0; const seen = new Map(); const unstyled = new Set();
  for (const width of widths) for (const scheme of schemes) {
    await b.look(width, scheme);
    for (const [at, p] of pages.entries()) {
      if (at % 10 === 0) console.error(`${width} ${scheme}: page ${at + 1} of ${pages.length}, ${new Date().toISOString().slice(11, 19)}`);
      const get2 = async (u, full) => {
        await b.open(u + p); await b.run(settle);
        if (u === urlB) for (const m of await b.run(missing, anchored)) unstyled.add(`${p}: ${m}`);
        return b.run(dump, full);
      };
      let a = await get2(urlA, false), c = await get2(urlB, false);
      let d = JSON.stringify(a) === JSON.stringify(c) ? [] : ['?'];
      if (d.length) { const x = await get2(urlA, true), y = await get2(urlB, true); d = differences(x, y); a = x; }      // a second reading, in full: a clock or a late part is no difference of the CSS
      elements += a.length; looks++; different += d.length;
      for (const line of d) { const key = line.replace(/^[^|]*\|/, ''); if (!seen.has(key)) seen.set(key, `${p} ${width} ${scheme}: ${line}`); }
      if (d.length) console.error(`${p} ${width} ${scheme}: ${d.length} differences`);
    }
    console.error(`done ${width} ${scheme}`);
  }
  console.log(`pages ${pages.length}, readings ${looks}, elements and pseudo-elements compared ${elements}, differences ${different}`);
  for (const line of [...seen.values()].slice(0, 80)) console.log(line);
  console.log(`elements of a part linked on use on a page without its file: ${unstyled.size}`);
  for (const line of [...unstyled].slice(0, 80)) console.log(line);
  await b.close();
}

const anchored = parts.filter((p) => p.linked).map((p) => [`c/${p.file.slice(p.file.lastIndexOf('/') + 1)}`, p.anchors]);

// runs in the page: names of parts linked on use that an element carries while the part's file is not there
function missing(files) {
  const has = (el, name) => (name.startsWith('.') ? (name.endsWith('*') ? [...el.classList].some((c) => c.startsWith(name.slice(1, -1))) : el.classList.contains(name.slice(1))) : name.startsWith('[') ? el.matches(name) : el.localName === name);
  const loaded = new Set([...document.querySelectorAll('link[rel="stylesheet"]')].filter((l) => l.sheet).map((l) => l.getAttribute('href').replace(/^\/a\/[0-9a-f]+\//, '')));
  const out = new Set();
  for (const el of document.body.querySelectorAll('*')) for (const [file, names] of files) if (!loaded.has(file)) { const n = names.find((x) => has(el, x)); if (n) out.add(`${file} (${n})`); }
  return [...out];
}

// runs in the page (live): from now on, every node that arrives or changes its class is asked for its file AT ONCE (a mutation observer runs before the next frame)
function watch(files, check) {
  const run = eval(`(${check})`);
  window.__unstyled = new Set();
  new MutationObserver(() => { for (const m of run(files)) window.__unstyled.add(m); }).observe(document.documentElement, { subtree: true, childList: true, attributes: true, attributeFilter: ['class'] });
}

// runs in the page (live): what a script can bring, as [kind, selector, index]
function triggers() {
  const out = [];
  for (const [kind, selector, most] of [['dialog', 'a[data-dialog][href]', 4], ['tab', '.tab-panel[data-swap] a[href]:not([aria-current])', 3], ['more', 'a[data-part]', 2], ['swap', 'b-swap a[href]', 2], ['chart', 'b-chart a[href]', 1], ['menu', 'b-dropdown button, b-date button, .menu-wrap > summary', 3]]) {
    const seen = new Set();
    [...document.querySelectorAll(selector)].forEach((el, i) => {
      const key = (el.getAttribute('href') || el.className || el.localName).replace(/[0-9a-f-]{36}/g, '') ;
      if (seen.size < most && !seen.has(key) && el.getClientRects().length) { seen.add(key); out.push([kind, selector, i]); }
    });
  }
  if (document.querySelector('b-endless')) out.push(['end', 'b-endless', 0]);
  return out;
}

async function live(urlA, urlB, sid) {
  const b = await browser();
  await b.cookie(urlA, sid); await b.cookie(urlB, sid);
  let elements = 0, different = 0, done = 0; const seen = new Map(); const unstyled = new Set(); const kinds = {};
  for (const width of widths) for (const scheme of schemes) {
    await b.look(width, scheme);
    for (const p of pages) {
      await b.open(urlB + p); await b.run(settle);
      for (const [kind, selector, index] of await b.run(triggers)) {
        const act = async (u, full) => {
          await b.open(u + p); await b.run(settle);
          await b.run(watch, anchored, missing.toString());
          await b.run((s, i, k) => { const el = document.querySelectorAll(s)[i]; if (!el) return; if (k === 'end') { el.scrollIntoView(false); scrollTo(0, 1e9); } else el.click(); }, selector, index, kind);
          await new Promise((r) => setTimeout(r, 700));
          await b.run(settle);
          if (u === urlB) for (const m of [...await b.run(() => [...(window.__unstyled || [])]), ...await b.run(missing, anchored)]) unstyled.add(`${p} ${kind} ${index}: ${m}`);
          return b.run(dump, full);
        };
        let x = await act(urlA, false), y = await act(urlB, false);
        let d = JSON.stringify(x) === JSON.stringify(y) ? [] : ['?'];
        if (d.length) { x = await act(urlA, true); d = differences(x, await act(urlB, true)); }
        elements += x.length; done++; different += d.length; kinds[kind] = (kinds[kind] || 0) + 1;
        for (const line of d) { const key = line.replace(/^[^|]*\|/, ''); if (!seen.has(key)) seen.set(key, `${p} ${kind} ${index} ${width} ${scheme}: ${line}`); }
        if (d.length) console.error(`${p} ${kind} ${index} ${width} ${scheme}: ${d.length} differences`);
      }
    }
    console.error(`done ${width} ${scheme}`);
  }
  console.log(`actions ${done} (${Object.entries(kinds).map((k) => k.join(' ')).join(', ')}), elements compared ${elements}, differences ${different}`);
  for (const line of [...seen.values()].slice(0, 80)) console.log(line);
  console.log(`parts shown before their file: ${unstyled.size}`);
  for (const line of [...unstyled].slice(0, 80)) console.log(line);
  await b.close();
}

function differences(a, c) {
  const out = [];
  if (a.length !== c.length) out.push(`(elements)| ${a.length} against ${c.length}`);
  for (let i = 0; i < Math.min(a.length, c.length); i++) {
    if (a[i][0] !== c[i][0]) { out.push(`(tree)| ${a[i][0]} against ${c[i][0]}`); break; }
    const x = a[i][1], y = c[i][1];
    for (const k of new Set([...Object.keys(x), ...Object.keys(y)])) if (x[k] !== y[k]) out.push(`${a[i][0]}| ${k}: ${x[k]} -> ${y[k]}`);
  }
  return out;
}

// runs in the page (order): pairs of rules of different files that both match one element with one specificity and give one property different values
function conflicts(sources) {
  const PSEUDO = /::?(before|after|placeholder|marker|backdrop|selection|-webkit-[\w-]+|file-selector-button|details-content)(?![\w-])/;
  const STATES = /:(hover|focus-visible|focus-within|focus|active|checked|disabled|target|popover-open|open|indeterminate|invalid|user-invalid|placeholder-shown|autofill)(?![\w-])/g;
  const split = (list) => { const out = []; let depth = 0, start = 0; for (let i = 0; i < list.length; i++) { const c = list[i]; if (c === '(' || c === '[') depth++; else if (c === ')' || c === ']') depth--; else if (c === ',' && !depth) { out.push(list.slice(start, i)); start = i + 1; } } out.push(list.slice(start)); return out.map((s) => s.trim()); };
  const weight = (s) => {
    let a = 0, b = 0, c = 0, i = 0;
    const name = () => { while (i < s.length && /[\w\u0080-\uffff-]|\\./.test(s[i])) i += s[i] === '\\' ? 2 : 1; };
    while (i < s.length) {
      const ch = s[i];
      if (ch === '#') { i++; name(); a++; }
      else if (ch === '.') { i++; name(); b++; }
      else if (ch === '[') { while (s[i] !== ']') i++; i++; b++; }
      else if (ch === ':') {
        const double = s[i + 1] === ':'; i += double ? 2 : 1; const from = i; name(); const n = s.slice(from, i);
        let inner = null;
        if (s[i] === '(') { let d = 0; const open = i; do { if (s[i] === '(') d++; else if (s[i] === ')') d--; i++; } while (d); inner = s.slice(open + 1, i - 1); }
        if (double || n === 'before' || n === 'after') c++;
        else if (n === 'where') { /* nothing */ }
        else if (['is', 'not', 'has'].includes(n)) { const w = split(inner).map(weight).sort((p, q) => q - p)[0]; a += Math.floor(w / 1e6); b += Math.floor(w / 1e3) % 1000; c += w % 1000; }
        else b++;
      } else if (/[a-zA-Z]/.test(ch)) { name(); c++; }
      else i++;
    }
    return a * 1e6 + b * 1e3 + c;
  };
  const subject = (s) => { let d = 0, at = 0; for (let i = 0; i < s.length; i++) { if (s[i] === '(' || s[i] === '[') d++; else if (s[i] === ')' || s[i] === ']') d--; else if (!d && ' >+~'.includes(s[i])) at = i + 1; } return s.slice(at); };
  const rules = [];
  sources.forEach(([file, linked, text], index) => {
    const sheet = new CSSStyleSheet(); sheet.replaceSync(text);
    let n = 0;
    const walk = (list, context, parent) => {
      for (const r of list) {
        if (r.selectorText !== undefined) {
          const full = parent ? split(r.selectorText).map((s) => (s.includes('&') ? s.replace(/&/g, `:is(${parent})`) : `:is(${parent}) ${s}`)) : split(r.selectorText);
          const decls = {};
          // a shorthand with var() leaves its longhands empty: then the rule's whole text stands for the value, so it counts as different
          for (const p of r.style) decls[p] = (r.style.getPropertyValue(p) || `var: ${r.style.cssText}`) + (r.style.getPropertyPriority(p) ? ' !' : '');
          for (const sel of full) {
            const pseudo = (sel.match(PSEUDO) || [''])[0].replace(/^::?/, '');
            // the combinators close first: the star goes only where a removed state left nothing ("a > :hover"), never beside a ">" that has its spaces
            const match = sel.replace(new RegExp(PSEUDO, 'g'), '').replace(STATES, '').replace(/\s*([>+~,])\s*/g, '$1').replace(/(^|[ >+~(,])(?=$|[ >+~),])/g, '$1*') || '*';
            const sub = subject(sel).replace(/:(not|has)\((?:[^()]|\([^()]*\))*\)/g, '');
            const classes = sub.match(/\.[\w-]+/g) || [];
            // under which name an element is asked about this rule at all: a class of its subject, else its tag, else every element
            const key = sub.includes('(') ? '*' : classes[0] || (sub.match(/^[a-z][\w-]*/) || ['*'])[0];
            rules.push({ above: sel.slice(0, sel.length - subject(sel).length).replace(/:(not|has)\((?:[^()]|\([^()]*\))*\)/g, '').match(/\.[\w-]+/g) || [], file, linked, index, n: n++, sel, context, pseudo, match, decls, key, w: weight(sel), classes, states: (sel.match(STATES) || []).sort().join('') });
          }
          if (r.cssRules?.length) walk(r.cssRules, context, full.join(','));
        } else if (r.cssRules && !/^@keyframes|^@-\w+-keyframes/.test(r.cssText)) walk(r.cssRules, context + ' ' + r.cssText.slice(0, r.cssText.indexOf('{')).trim(), parent);
      }
    };
    walk(sheet.cssRules, '', null);
  });
  const found = new Map();
  const apart = (x, y) => {
    const bounds = (c) => ({ min: Math.max(0, ...[...c.matchAll(/min-width:\s*(\d+)px/g)].map((m) => +m[1])), max: Math.min(1e9, ...[...c.matchAll(/max-width:\s*([\d.]+)px/g)].map((m) => +m[1])) });
    const a = bounds(x), b = bounds(y);
    return a.min > b.max || b.min > a.max;
  };
  const check = (x, y, how) => {
    if (x.file === y.file || !(x.linked || y.linked) || x.w !== y.w || x.pseudo !== y.pseudo || apart(x.context, y.context)) return;
    // two states that exclude nothing may both hold; a rule of a state beats the plain one only by its specificity, which is equal here
    for (const [p, v] of Object.entries(x.decls)) {
      const o = y.decls[p];
      if (o === undefined || o === v || (v.endsWith(' !') !== o.endsWith(' !'))) continue;
      const [first, second] = x.index < y.index ? [x, y] : [y, x];
      // a rule of a part linked on use stands behind all of kit.css: only an earlier one of them can change the winner
      if (!first.linked) continue;
      // both linked: a page links them in the order of kit.parts, but a script adds a late one at the end, so these are named too
      const key = `${second.linked ? 'BOTH LINKED ' : ''}${first.file} [${first.context.trim()}] ${first.sel}  <  ${second.file} [${second.context.trim()}] ${second.sel}`;
      if (!found.has(key)) found.set(key, { how, props: new Set() });
      found.get(key).props.add(p);
    }
  };
  // by the elements of this page
  const keyed = new Map();
  for (const r of rules) { if (!keyed.has(r.key)) keyed.set(r.key, []); keyed.get(r.key).push(r); }
  for (const el of document.querySelectorAll('*')) {
    const hit = [];
    for (const k of ['*', el.localName, ...[...el.classList].map((c) => '.' + c)]) for (const r of keyed.get(k) || []) { try { if (el.matches(r.match)) hit.push(r); } catch { /* a selector this cannot ask about */ } }
    for (const x of hit) if (x.linked) for (const y of hit) if (x !== y && (!y.linked || x.n < y.n || x.index < y.index)) check(x, y, 'element');
  }
  // by the names: the same class is the subject of both, so one element may carry both rules where no page here shows it
  const by = new Map();
  for (const r of rules) for (const c of r.classes) { if (!by.has(c)) by.set(c, []); by.get(c).push(r); }
  for (const list of by.values()) for (let i = 0; i < list.length; i++) for (let j = i + 1; j < list.length; j++) if (list[i].classes.join() === list[j].classes.join() && list[i].states === list[j].states && (list[i].above.every((c) => list[j].above.includes(c)) || list[j].above.every((c) => list[i].above.includes(c)))) check(list[i], list[j], 'class');
  return [...found].map(([k, v]) => [k, v.how, [...v.props].join(' ')]);
}

async function order(url, sid) {
  const moved = opt('--moved', null)?.split(',');
  const sources = parts.map((p) => [p.file, moved ? moved.some((m) => p.file.endsWith(m)) : p.linked, fs.readFileSync(path.join(ui, p.file), 'utf8')]);
  const b = await browser();
  await b.cookie(url, sid);
  await b.look(1440, 'light');
  const all = new Map();
  for (const p of pages) {
    await b.open(url + p); await b.run(settle);
    for (const [k, how, props] of await b.run(conflicts, sources)) if (!all.has(k) || how === 'element') all.set(k, `${how} ${p}: ${k}  {${props}}`);
  }
  console.log(`rule pairs whose order decides: ${all.size}`);
  for (const line of [...all.values()].sort()) console.log(line);
  await b.close();
}

if (mode === 'cost') await cost(args[0], args[1]);
else if (mode === 'compare') await compare(args[0], args[1], args[2]);
else if (mode === 'live') await live(args[0], args[1], args[2]);
else if (mode === 'order') await order(args[0], args[1]);
else { console.error('usage: css-check.mjs cost|compare|live|order (see the head of the file)'); process.exit(2); }
process.exit(0);
