// The made-up program of the desk demo: it says to the desk that frames it what a real program says through baseDesk (the messages of dock.js), and only to its own origin.
const root = document.querySelector('.program-demo');
const words = (root?.dataset.words ?? '').split('|');
const said = root?.querySelector('.program-said');
const send = (m) => window.parent.postMessage(m, location.origin);
let bar = 'full', open = '', tick = 0, sizing = false;

function tools() {
  const [net, keys, screen, sound, files, clip, connect] = words;
  const cpu = 18 + (tick * 7) % 60;
  const menus = [['net', 'plug', net], ['keys', 'keyboard', keys], ['screen', 'monitor', screen], ['sound', 'volume', sound], ['files', 'folder', files], ['clip', 'clipboard', clip]];
  const name = { id: 'session', pill: true, mark: { colour: 2, label: 'TES', kind: 'desktop' }, text: 'Test-Desktop', label: 'Test-Desktop', chevron: true };
  const load = [['cpu', 'cpu', `${cpu} %`, cpu], ['ram', 'memory', `${(4 + (tick % 10) / 10).toFixed(1)} / 7.5 GB`, 56 + (tick % 10)], ['disk', 'disk', '118 / 147 GB', 80]];
  const menu = (extra) => menus.map(([id, icon, text]) => ({ id, icon, text, label: text, ...extra, ...(open === id ? { open: true } : {}) }));
  if (bar === 'old') return [name, ...menus.map(([id, icon, text]) => ({ id, icon, text, label: text })), ...load.map(([id, , text]) => ({ id: 'load-' + id, end: true, text, label: text }))];
  if (bar === 'plain') return [...menu({}).slice(0, 3), { id: 'connect', icon: 'plus', text: connect, label: connect, go: true }];
  if (bar === 'colours') return [name, ...[0, 1, 2, 3, 4, 5, 6, 7, 8, 9].map((colour) => ({ id: 'go' + colour, text: connect, label: connect, go: true, colour }))];
  const give = { cpu: undefined, ram: 2, disk: 1 };
  return [name, ...menu({ tray: 'menu' }), ...load.map(([id, icon, text, meter]) => ({ id: 'load-' + id, end: true, icon, text, meter, label: text, ...(give[id] ? { give: give[id] } : {}) }))];
}
const tell = () => send({ t: 'base.desk.bar', tools: tools() });

if (root && window.parent !== window) {
  addEventListener('message', (e) => {
    if (e.source !== window.parent || e.origin !== location.origin) return;
    if (e.data?.t === 'base.desk.hello') tell();
    else if (e.data?.t === 'base.desk.tool') { open = open === e.data.id ? '' : String(e.data.id); said.textContent = open ? `${root.dataset.open}: ${open}` : ''; tell(); }
    else if (e.data?.t === 'base.desk.sizing') { sizing = e.data.on === true; said.textContent = `${root.dataset.sizing}: ${sizing ? 'on' : 'off'}`; }
  });
  root.addEventListener('click', (e) => { const b = e.target.closest('[data-bar]'); if (b) { bar = b.dataset.bar; open = ''; tell(); } });
  send({ t: 'base.desk.hello' });
  setInterval(() => { tick++; tell(); }, 1000);
}
