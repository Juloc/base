// The app's helper Kit/dock.js (copied as dock.src.js): one bad item never drops the whole list; it keeps only what the desk takes (decision 475).
import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import fs from 'node:fs';
import { acceptDock } from './DockFilter.mjs';

const DESK = 'https://desk.example';
function load() {
  const sent = [];
  const parent = { postMessage: (m, o) => sent.push([m, o]) };
  const win = { parent, addEventListener() {} };
  const ctx = { document: { querySelector: () => ({ content: DESK }) }, window: win, addEventListener() {}, URL, String, Array, Number, Set };
  Object.assign(ctx, { window: Object.assign(win, { parent }) });
  const src = fs.readFileSync(new URL('./dock.src.js', import.meta.url), 'utf8').replace(/^export /m, '');
  vm.runInNewContext(src, ctx);
  return { dock: win.baseDock, sent };
}

test('the helper drops invalid and duplicate items, clamps the count, cuts the title and keeps at most 50, so the desk takes the message', () => {
  const { dock, sent } = load();
  const many = Array.from({ length: 80 }, (_, i) => ({ id: 'i' + i, title: 't', active: false }));
  dock.set([{ id: 'bad id!', title: 'x', active: true }, { id: '', title: 'x' }, null, 5, { id: 'a', title: 'T'.repeat(500), active: true, count: 500 },
    { id: 'a', title: 'dup' }, { id: 'n', title: 'n', count: -4 }, { id: 'l'.repeat(65), title: 'x' }, ...many]);
  const posted = JSON.parse(JSON.stringify(sent.at(-1)[0]));      // out of the vm's realm
  const items = posted.items;
  assert.equal(sent.at(-1)[1], DESK);
  assert.equal(items.length, 50);
  assert.deepEqual(items.slice(0, 2).map((i) => i.id), ['a', 'n']);
  assert.equal(items[0].count, 99);
  assert.equal(items[1].count, 0);
  assert.equal(items[0].title.length, 80);
  const frame = {};
  assert.notEqual(acceptDock({ data: posted, origin: 'https://app.example', source: frame }, frame, 'https://app.example', true), null);
});
