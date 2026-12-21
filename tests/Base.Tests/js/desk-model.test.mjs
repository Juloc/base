// The taskbar's model (decision 819): the strokes of a key, the rows of the window list, what the X closes, and what is dropped as stale. Run by DeskTaskbarTests in node on a copy of DeskModel.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { MAX_STROKES, keyOf, groupEntries, frontOf, strokes, rows, resolve, closeTarget, dropStale, startPlace, WALL_ROW, sessionsOf, activeSession, groupKeys, sessionRows, sessionTarget } from './DeskModel.js';

const w = (id, app, over = {}) => ({ session: '', id, app, title: 'T' + id, min: false, front: false, ...over });

test('the active app has one accent stroke per open window, a minimised window counts, at most five', () => {
  const todo = [w('a', 'todo', { front: true }), w('b', 'todo'), w('c', 'todo', { min: true })];
  const front = frontOf(todo);
  assert.deepEqual(strokes(todo, front), { accent: 3, grey: false });
  const one = [w('a', 'x', { front: true })];
  assert.deepEqual(strokes(one, frontOf(one)), { accent: 1, grey: false });
  const many = Array.from({ length: 8 }, (_, i) => w('m' + i, 'many', { front: i === 0 }));
  assert.equal(strokes(many, frontOf(many)).accent, MAX_STROKES);
  for (const n of [2, 3, 4, 5]) {
    const l = Array.from({ length: n }, (_, i) => w('k' + i, 'k', { front: i === 0 }));
    assert.equal(strokes(l, frontOf(l)).accent, n, n + ' windows are ' + n + ' strokes');
  }
});

test('an app in the background has one short grey stroke, an app with no window none', () => {
  const a = [w('a', 'one', { front: true })], b = [w('b', 'two'), w('c', 'two')];
  const front = frontOf([...a, ...b]);
  assert.deepEqual(strokes(b, front), { accent: 0, grey: true });          // two windows in the background: still one grey stroke
  assert.deepEqual(strokes([], front), { accent: 0, grey: false });
});

test('when every window is minimised nobody is active: every open app is grey', () => {
  const all = [w('a', 'one', { min: true, front: true }), w('b', 'two', { min: true })];
  assert.equal(frontOf(all), null);
  assert.deepEqual(strokes([all[0]], null), { accent: 0, grey: true });
});

test('a local and a remote app of the same name are two keys, and the strokes follow the front window of either', () => {
  const entries = [w('a', 'notes', { front: true }), { session: 's1', id: '7', app: 'notes', title: 'Remote notes', min: false, front: false }, { session: 's1', id: '8', app: 'notes', title: 'More', min: false, front: false }];
  const g = groupEntries(entries);
  assert.deepEqual([...g.keys()], ['|notes', 's1|notes']);
  const front = frontOf(entries);
  assert.equal(strokes(g.get('|notes'), front).accent, 1);
  assert.deepEqual(strokes(g.get('s1|notes'), front), { accent: 0, grey: true });
  const remoteFront = entries.map((e) => ({ ...e, front: e.id === '8' }));
  assert.equal(strokes(groupEntries(remoteFront).get('s1|notes'), frontOf(remoteFront)).accent, 2);
  assert.equal(keyOf(entries[1]), 's1|notes');
});

test('the rows are one per window with the title, the front one is current, nothing else', () => {
  const list = [w('a', 'x', { front: true, title: 'First' }), w('b', 'x', { title: 'Second', min: true })];
  const r = rows(list, frontOf(list));
  assert.deepEqual(r, [{ session: '', id: 'a', title: 'First', current: true, min: false }, { session: '', id: 'b', title: 'Second', current: false, min: true }]);
  assert.deepEqual(Object.keys(r[0]).sort(), ['current', 'id', 'min', 'session', 'title']);
});

test('the X of a row closes only that window and nothing else, and says nothing of activating it', () => {
  const entries = [w('a', 'x', { front: true }), w('b', 'x'), { session: 's1', id: 'a', app: 'x', title: 'same id, other session', min: false, front: false }];
  assert.deepEqual(closeTarget(entries, { session: '', id: 'b' }), { session: '', id: 'b' });
  assert.deepEqual(closeTarget(entries, { session: 's1', id: 'a' }), { session: 's1', id: 'a' });       // the same id in another session is another window
  assert.deepEqual(Object.keys(closeTarget(entries, { session: '', id: 'b' })).sort(), ['id', 'session']);
  assert.equal(closeTarget(entries, { session: '', id: 'zzz' }), null);
  assert.equal(closeTarget(entries, null), null);
  assert.equal(closeTarget(entries, { session: 's2', id: 'a' }), null);
});

test('a row made for a session that changed is stale: it resolves to nothing', () => {
  const before = [{ session: 's1', id: '7', app: 'x', title: 't', min: false, front: false }];
  const ref = { session: 's1', id: '7' };
  assert.ok(resolve(before, ref));
  const after = [{ session: 's2', id: '7', app: 'x', title: 'other machine', min: false, front: false }];      // the person switched machines, the id 7 is a window of another one
  assert.equal(resolve(after, ref), null);
  assert.equal(closeTarget(after, ref), null);
});

test('entries of a session that is not live and windows a session no longer lists are dropped, the desk\'s own stay', () => {
  const entries = [w('a', 'x'), { session: 's1', id: '1', app: 'x' }, { session: 's1', id: '2', app: 'x' }, { session: 'gone', id: '1', app: 'x' }];
  const live = new Map([['s1', new Set(['1'])]]);
  assert.deepEqual(dropStale(entries, live).map((e) => e.session + '/' + e.id), ['/a', 's1/1']);
  assert.deepEqual(dropStale(entries, new Map()).map((e) => e.session + '/' + e.id), ['/a']);
});

test('a new window opens under the wall row, cascades, and stays inside the work area', () => {
  const first = startPlace(0, 816);
  assert.ok(Math.abs(first.y * 816 - WALL_ROW) < 1, 'the first window starts at the end of the row');
  assert.ok(startPlace(1, 816).y > first.y && startPlace(1, 816).x > first.x);
  assert.equal(startPlace(6, 816).y, first.y, 'the cascade starts again after six');
  for (let n = 0; n < 12; n++) { const p = startPlace(n, 816); assert.ok(p.y + p.h <= 1, 'inside at ' + n); }
  assert.ok(startPlace(0, 300).y <= 0.3, 'a low screen does not push it down');
});

const r = (session, id, app, over = {}) => w(id, app, { session, ...over });

test('the remote group shows one session: the front window\'s, else the last active one while it has a window, else the first', () => {
  const e = [w('l', 'todo', { front: true }), r('office', '1', 'mail'), r('office', '2', 'files'), r('laptop', '1', 'mail')];
  assert.equal(activeSession(e, ''), 'office');                 // a local window is in front, no session before: the first one
  assert.equal(activeSession(e, 'laptop'), 'laptop');           // a local app in front keeps the last session in the group
  assert.equal(activeSession(e, 'gone'), 'office');             // a session that has no window any more is not kept
  const f = [r('office', '1', 'mail'), r('laptop', '1', 'mail', { front: true })];
  assert.equal(activeSession(f, 'office'), 'laptop');           // the front window wins over the last one
  assert.equal(activeSession([w('l', 'todo')], 'office'), '');  // no session: no group
});

test('the keys of the group are the programs of the active session only, in the order first seen, each with its windows', () => {
  const e = [r('office', '1', 'mail'), r('laptop', '1', 'mail'), r('office', '2', 'files'), r('office', '3', 'mail'), w('l', 'todo')];
  const k = groupKeys(e, 'office');
  assert.deepEqual(k.map((x) => x.app), ['mail', 'files']);
  assert.deepEqual(k[0].list.map((x) => x.id), ['1', '3']);
  assert.deepEqual(groupKeys(e, 'laptop').map((x) => x.app), ['mail']);
  assert.deepEqual(groupKeys(e, ''), []);
});

test('the session rows list every session, also one that is minimised; a click brings back the window that was last in front', () => {
  const e = [r('office', '1', 'mail', { min: true }), r('office', '2', 'files', { min: true }), r('laptop', '1', 'mail'), r('laptop', '2', 'files', { min: true })];
  assert.deepEqual(sessionRows(e, 'laptop'), [{ session: 'office', current: false, min: true }, { session: 'laptop', current: true, min: false }]);
  assert.equal(sessionTarget(e, 'office', '2').id, '2');        // the one that was last in front
  assert.equal(sessionTarget(e, 'laptop', 'x').id, '1');        // it is gone: the first that is not minimised
  assert.equal(sessionTarget(e, 'office', '').id, '1');         // all minimised: the first
  assert.equal(sessionTarget(e, 'nobody', '1'), null);          // a session that is gone has no target
  assert.equal(sessionsOf(e).size, 2);
});
