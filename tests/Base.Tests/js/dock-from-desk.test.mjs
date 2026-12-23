// What the helper in the app's frame takes from the desk (Kit/dock.js fromDesk): fixed shapes only. Run by DeskDockTests in node.
import test from 'node:test';
import assert from 'node:assert/strict';
globalThis.window = globalThis; globalThis.document = { querySelector: () => null }; globalThis.location = { href: 'https://remote.example/' };
const { fromDesk } = await import('./dock.mjs');

test('the asks of the desk, and nothing else', () => {
  assert.deepEqual(fromDesk({ t: 'base.desk.hello', can: ['session', 'bar', 'launch', 'BAD', 5] }), { type: 'hello', can: ['session', 'bar', 'launch'] });
  assert.deepEqual(fromDesk({ t: 'base.desk.remote', action: 'activate', session: 'c.1', id: '101' }), { type: 'remote', action: 'activate', session: 'c.1', id: '101' });
  assert.deepEqual(fromDesk({ t: 'base.desk.remote', action: 'launch', session: 'c.1', app: 'thunar.desktop' }), { type: 'remote', action: 'launch', session: 'c.1', app: 'thunar.desktop' });
  assert.deepEqual(fromDesk({ t: 'base.desk.tool', id: 'view', x: 512, w: 80 }), { type: 'tool', id: 'view', x: 512, w: 80 });
  assert.deepEqual(fromDesk({ t: 'base.desk.blur' }), { type: 'blur' });
  for (const d of [null, 'x', [], { t: 'base.desk.remote', action: 'format', session: 'c.1' }, { t: 'base.desk.remote', action: 'close', session: '../x' }, { t: 'base.desk.remote', action: 'close', session: 'c.1', id: 7 },
    { t: 'base.desk.tool', id: 'View', x: 1, w: 1 }, { t: 'base.desk.tool', id: 'view', x: 'no', w: 1 }, { t: 'base.desk.hello' }, { t: 'other' }])
    assert.equal(fromDesk(d), null, JSON.stringify(d));
});
