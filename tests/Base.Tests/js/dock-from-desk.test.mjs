// What the helper in the app's frame takes from the desk (Kit/dock.js fromDesk): fixed shapes only. Run by DeskDockTests in node.
import test from 'node:test';
import assert from 'node:assert/strict';
globalThis.window = globalThis; globalThis.document = { querySelector: () => null }; globalThis.location = { href: 'https://remote.example/' };
const { fromDesk } = await import('./dock.mjs');

test('the asks of the desk, and nothing else', () => {
  assert.deepEqual(fromDesk({ t: 'base.desk.hello', can: ['session', 'bar', 'launch', 'BAD', 5] }), { type: 'hello', can: ['session', 'bar', 'launch'] });
  const all = ['session', 'bar', 'launch', 'groups', 'title', 'tray', 'meter', 'give', 'sizing'];
  assert.deepEqual(fromDesk({ t: 'base.desk.hello', can: all }), { type: 'hello', can: all });
  assert.deepEqual(fromDesk({ t: 'base.desk.sizing', on: true }), { type: 'sizing', on: true });
  for (const on of [undefined, null, 1, 'true', {}]) assert.equal(fromDesk({ t: 'base.desk.sizing', on }), null);
  assert.deepEqual(fromDesk({ t: 'base.desk.remote', action: 'activate', session: 'c.1', id: '101' }), { type: 'remote', action: 'activate', session: 'c.1', id: '101' });
  assert.deepEqual(fromDesk({ t: 'base.desk.remote', action: 'launch', session: 'c.1', app: 'thunar.desktop' }), { type: 'remote', action: 'launch', session: 'c.1', app: 'thunar.desktop' });
  assert.deepEqual(fromDesk({ t: 'base.desk.tool', id: 'view', x: 512, w: 80 }), { type: 'tool', id: 'view', x: 512, w: 80 });
  for (const action of ['end', 'again', 'cad']) assert.deepEqual(fromDesk({ t: 'base.desk.remote', action, session: 'c.1' }), { type: 'remote', action, session: 'c.1' });
  assert.deepEqual(fromDesk({ t: 'base.desk.remote', action: 'pin', session: 'c.1', app: 'a', on: true }), { type: 'remote', action: 'pin', session: 'c.1', app: 'a', on: true });
  assert.deepEqual(fromDesk({ t: 'base.desk.remote', action: 'order', session: 'c.1', apps: ['a', 'b'] }), { type: 'remote', action: 'order', session: 'c.1', apps: ['a', 'b'] });
  for (const d of [{ on: 'yes' }, { apps: 'a' }, { apps: ['../x'] }, { apps: Array.from({ length: 81 }, () => 'a') }]) assert.equal(fromDesk({ t: 'base.desk.remote', action: 'order', session: 'c.1', ...d }), null);
  assert.deepEqual(fromDesk({ t: 'base.desk.blur' }), { type: 'blur' });
  assert.deepEqual(fromDesk({ t: 'base.desk.nozoom' }), { type: 'nozoom' });      // decision 996
  assert.deepEqual(fromDesk({ t: 'base.desk.keys', locked: true }), { type: 'keys', locked: true });
  for (const d of [null, 'x', [], { t: 'base.desk.remote', action: 'format', session: 'c.1' }, { t: 'base.desk.remote', action: 'close', session: '../x' }, { t: 'base.desk.remote', action: 'close', session: 'c.1', id: 7 },
    { t: 'base.desk.tool', id: 'View', x: 1, w: 1 }, { t: 'base.desk.tool', id: 'view', x: 'no', w: 1 }, { t: 'base.desk.hello' }, { t: 'base.desk.keys' }, { t: 'base.desk.keys', locked: 'yes' }, { t: 'other' }])
    assert.equal(fromDesk(d), null, JSON.stringify(d));
});

test('a framed page says its wish for the keys at the desk\'s origin, again after its load, and hears the answer only from the desk', async () => {
  const sent = [], on = {}, parent = { postMessage: (m, to) => sent.push([m, to]) };
  Object.assign(globalThis, { parent, addEventListener: (t, f) => { on[t] = f; }, document: { querySelector: () => ({ content: 'https://os.example' }) } });
  const { baseDesk } = await import('./dock.mjs?framed');
  on.load(); assert.deepEqual(sent, [], 'a page that wants nothing says nothing');
  assert.equal(baseDesk.keys('yes'), false); assert.equal(baseDesk.keys(true), true); on.load(); baseDesk.keys(false); on.load();
  const say = (all) => [{ t: 'base.desk.keys', all }, 'https://os.example'];
  assert.deepEqual(sent, [say(true), say(true), say(false)]);
  const heard = []; baseDesk.on('keys', (m) => heard.push(m.locked));
  const data = { t: 'base.desk.keys', locked: true };
  on.message({ source: {}, origin: 'https://os.example', data }); on.message({ source: parent, origin: 'https://evil.example', data });
  assert.deepEqual(heard, []);
  on.message({ source: parent, origin: 'https://os.example', data });
  assert.deepEqual(heard, [true]);
});

test('on a phone the page says where it stands, loads the pull, and opens its own link: open says false (decision 1132)', async () => {
  const sent = [], head = [], parent = { postMessage: (m) => sent.push(m) };
  Object.assign(globalThis, { parent, name: 'b-phone-shell', location: { href: 'https://remote.example/', origin: 'https://remote.example' }, addEventListener: () => {}, document: { querySelector: () => ({ content: 'https://os.example' }), createElement: () => ({}), head: { append: (e) => head.push(e) } } });
  const { baseDesk } = await import('./dock.mjs?phone');
  assert.deepEqual(sent, [{ t: 'base.desk.at', url: 'https://remote.example/' }]);
  assert.deepEqual(head.map((e) => String(e.src).split('/').at(-1)), ['FramePull.js']);
  sent.length = 0;
  assert.equal(baseDesk.open('/session/7', 'x'), false);
  assert.deepEqual(sent, []);
  globalThis.name = '';
  assert.equal(baseDesk.open('/session/7', 'x'), true);
  assert.equal(sent[0].url, 'https://remote.example/session/7');
});

test('a desk without zoom: the program takes the class and the two files once, the stylesheet first, and only from the desk (decision 996)', async () => {
  const on = {}, classes = new Set(), head = [], parent = { postMessage: () => {} };
  const document = {
    querySelector: () => ({ content: 'https://os.example' }),
    createElement: (tag) => ({ tag }),
    documentElement: { classList: { contains: (c) => classes.has(c), add: (c) => classes.add(c) } },
    head: { prepend: (e) => head.unshift(e), append: (e) => head.push(e) },
  };
  Object.assign(globalThis, { parent, addEventListener: (t, f) => { on[t] = f; }, document });
  await import('./dock.mjs?nozoom');
  const ask = (origin) => on.message({ source: parent, origin, data: { t: 'base.desk.nozoom' } });
  ask('https://else.example'); assert.equal(head.length, 0);
  ask('https://os.example'); ask('https://os.example');
  assert.deepEqual([...classes], ['app-nozoom']);
  assert.deepEqual(head.map((e) => e.tag), ['link', 'script']);
  assert.match(head[0].href, /c\/AppTouch\.css$/);
});

test('back means back (decision 1061): the two asks of the desk are exactly their type, the page says only whether it can, and never an address', async () => {
  assert.deepEqual(fromDesk({ t: 'base.desk.back' }), { type: 'back' });
  assert.deepEqual(fromDesk({ t: 'base.desk.backbar' }), { type: 'backbar' });
  for (const d of [{ t: 'base.desk.back', url: '/x' }, { t: 'base.desk.back', can: true }, { t: 'base.desk.backbar', on: false }]) assert.equal(fromDesk(d), null, JSON.stringify(d));
  const sent = [], parent = { postMessage: (m, to) => sent.push([m, to]) };
  Object.assign(globalThis, { parent, addEventListener: () => {}, document: { querySelector: () => ({ content: 'https://os.example' }) } });
  const { baseDesk } = await import('./dock.mjs?back');
  assert.equal(baseDesk.back('/items'), false);
  assert.equal(baseDesk.back(true), true);
  assert.deepEqual(sent, [[{ t: 'base.desk.back', can: true }, 'https://os.example']]);
});
