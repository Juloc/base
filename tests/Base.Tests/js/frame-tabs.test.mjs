// The model of FrameTabs (decision 962), run by FrameTabsTests in node: FrameTabsModel.mjs is a copy of Components/FrameTabs/FrameTabsModel.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { FrameTabsModel, START } from './FrameTabsModel.mjs';

const make = (max) => new FrameTabsModel({ isPage: (h) => h.startsWith('/s/'), keyOf: (h) => h.split('?')[0], max });
const open = (m) => m.tabs.map((x) => x.href);

test('the same page is not opened twice, another one on request; an address that is none of the pages never', () => {
  const m = make();
  assert.deepEqual(m.open('/s/a'), { id: 't1', made: true });
  assert.deepEqual(m.open('/s/b'), { id: 't2', made: true });
  assert.deepEqual(m.open('/s/a?x=1'), { id: 't1', made: false });
  assert.equal(m.front, 't1');
  assert.equal(m.open('/s/a', { another: true }).made, true);
  for (const bad of ['/settings', 'https://example.com/s/a', undefined, null]) assert.equal(m.open(bad), null);
  assert.deepEqual(open(m), ['/s/a', '/s/b', '/s/a']);
});

test('closing the one in front brings the one before, never the start while another is open', () => {
  const m = make();
  m.open('/s/a'); m.open('/s/b'); m.open('/s/c'); m.show('t1');
  m.close('t1'); assert.equal(m.front, 't3');
  m.show(START); m.show('t3'); m.close('t3'); assert.equal(m.front, 't2');
  m.close('t2'); assert.equal(m.front, START);
  assert.equal(m.close(START), false);
});

test('stepping goes round with the start, moving keeps every tab, and there is a limit', () => {
  const m = make(3);
  m.open('/s/a'); m.open('/s/b'); m.open('/s/c');
  assert.equal(m.open('/s/d'), 'full');
  m.step(1); assert.equal(m.front, START); m.step(-1); assert.equal(m.front, 't3');
  assert.equal(m.move('t1', 't3'), true); assert.deepEqual(open(m), ['/s/b', '/s/c', '/s/a']);
  assert.equal(m.move('t1', 't2'), true); assert.deepEqual(open(m), ['/s/a', '/s/b', '/s/c']);
  assert.equal(m.move('t1', 'x'), false);
});

test('a reload brings the tabs and the one in front back; what was kept is not believed', () => {
  const m = make(); m.open('/s/a'); m.open('/s/b'); m.show('t1');
  const again = make().restore(m.save());
  assert.deepEqual(open(again), ['/s/a', '/s/b']); assert.equal(again.front, 't1');
  assert.equal(make().restore('{"open":["/evil",7,"/s/a"],"front":0}').front, START);
  for (const bad of [null, '', 'x', '[]', '{"open":5}']) assert.equal(make().restore(bad).front, START);
});
