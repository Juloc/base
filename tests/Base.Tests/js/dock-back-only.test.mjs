// The helper of an app without the dock opt-in (decision 1069): the server marks the meta element, and only back is there. Run by DeskDockTests in node (dock.mjs is a copy of Kit/dock.js).
import test from 'node:test';
import assert from 'node:assert/strict';

const DESK = 'https://desk.example', sent = [], heard = {};
const parent = { postMessage: (message, origin) => sent.push([message, origin]) };
globalThis.window = globalThis;
globalThis.parent = parent;
globalThis.addEventListener = (type, fn) => { heard[type] = fn; };
globalThis.document = { querySelector: () => ({ content: DESK, getAttribute: (name) => (name === 'data-only' ? 'back' : null) }), documentElement: { classList: { contains: () => false, add: () => assert.fail('nothing of the desk changes this page') } } };
globalThis.location = { href: 'https://app.example/', origin: 'https://app.example' };
await import('./dock.mjs?back-only');

test('back and its two asks, nothing else', () => {
  assert.deepEqual(Object.keys(window.baseDesk).sort(), ['back', 'on']);
  assert.equal(window.baseDock, undefined);
  assert.equal(window.baseDesk.back(true), true);
  assert.deepEqual(sent, [[{ t: 'base.desk.back', can: true }, DESK]]);
  const got = [];
  for (const type of ['hello', 'remote', 'tool', 'blur', 'keys', 'sizing', 'back', 'backbar']) window.baseDesk.on(type, (m) => got.push(m.type));
  const from = (data) => heard.message({ data, source: parent, origin: DESK });
  from({ t: 'base.desk.hello', can: [] });
  from({ t: 'base.desk.blur' });
  from({ t: 'base.desk.nozoom' });
  from({ t: 'base.desk.tool', id: 'a', x: 1, w: 1 });
  from({ t: 'base.desk.backbar' });
  from({ t: 'base.desk.back' });
  heard.message({ data: { t: 'base.desk.back' }, source: {}, origin: DESK });
  assert.deepEqual(got, ['backbar', 'back']);
});
