// The keys the desk holds for the program in front (FrameKeys.js, decision 967): when, for whom, and that they always go back. Run by DeskDockTests in node.
import test from 'node:test';
import assert from 'node:assert/strict';
import { FrameKeys } from './FrameKeys.js';

const tick = () => new Promise((r) => setTimeout(r, 0));
function desk({ refuse = false, keyboard } = {}) {
  const log = [], told = [];
  const k = keyboard === null ? undefined : { lock: async (...a) => { log.push('lock' + a.length); if (refuse) throw new Error('no'); }, unlock: () => log.push('unlock') };
  return { log, told, keys: new FrameKeys({ keyboard: k, tell: (win, m) => { assert.equal(m.t, 'base.desk.keys'); told.push([win.name, m.locked]); } }) };
}
const win = (name) => ({ name }), frame = () => ({ tagName: 'IFRAME' }), all = { tagName: 'B-DESK' };

test('all keys, without a list, for the window in front that wants them, in full screen, when the desk names its app', async () => {
  const d = desk(), a = win('a'), fa = frame(), now = { front: a, frame: fa, named: 'microphone keys', full: fa };
  d.keys.check(now); assert.deepEqual(d.log, [], 'it did not say that it wants them');
  d.keys.want(a, true);
  for (const no of [{ full: null }, { named: 'microphone' }, { named: undefined }, { front: null, frame: null }, { full: frame() }, { frame: null }]) { d.keys.check({ ...now, ...no }); assert.deepEqual(d.log, [], JSON.stringify(no)); }
  d.keys.check(now); d.keys.check(now); await tick();
  assert.deepEqual(d.log, ['lock0']); assert.deepEqual(d.told, [['a', true]]);
  d.keys.check({ ...now, full: null });
  assert.deepEqual(d.log, ['lock0', 'unlock']); assert.deepEqual(d.told.at(-1), ['a', false]);
  d.keys.check({ ...now, full: all }); assert.equal(d.log.at(-1), 'lock0', 'the desk itself in full screen counts for the window in front');
});
test('a program that takes it back, another window in front, a reload, a close and the end of the desk give the keys back', async () => {
  for (const back of [(k, a) => k.want(a, false), (k, a) => k.forget(a), (k, a, now) => { now.front = win('b'); now.frame = frame(); }, (k, a, now) => { now.front = now.frame = null; }]) {
    const d = desk(), a = win('a'), now = { front: a, frame: frame(), named: 'keys', full: all };
    d.keys.want(a, true); d.keys.check(now); await tick(); back(d.keys, a, now); d.keys.check(now);
    assert.deepEqual(d.log, ['lock0', 'unlock']); assert.deepEqual(d.told, [['a', true], ['a', false]]);
  }
  const d = desk(), a = win('a'); d.keys.want(a, true); d.keys.check({ front: a, frame: frame(), named: 'keys', full: all }); d.keys.end(); d.keys.end();
  assert.deepEqual(d.log, ['lock0', 'unlock']);
  assert.equal(d.keys.wants(a), true); d.keys.forget(a); assert.equal(d.keys.wants(a), false);
});
test('from one program to another that wants them too: the first hears no, the second yes', async () => {
  const d = desk(), a = win('a'), b = win('b'); d.keys.want(a, true); d.keys.want(b, true);
  d.keys.check({ front: a, frame: frame(), named: 'keys', full: all }); await tick(); d.keys.check({ front: b, frame: frame(), named: 'keys', full: all }); await tick();
  assert.deepEqual(d.told, [['a', true], ['a', false], ['b', true]]);
});
test('a browser that refuses or cannot: the program hears no; an answer that comes too late is not passed on', async () => {
  const a = win('a'), now = { front: a, frame: frame(), named: 'keys', full: all };
  for (const d of [desk({ refuse: true }), desk({ keyboard: null })]) { d.keys.want(a, true); d.keys.check(now); await tick(); assert.deepEqual(d.told, [['a', false]]); }
  const late = desk(); late.keys.want(a, true); late.keys.check(now); late.keys.check({ ...now, full: null }); await tick();
  assert.deepEqual(late.told, [['a', false]]);
});
