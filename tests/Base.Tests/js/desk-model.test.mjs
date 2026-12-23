// The taskbar's model (decision 819): the strokes of a key, the rows of the window list, what the X closes, and what is dropped as stale. Run by DeskTaskbarTests in node on a copy of DeskModel.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { MAX_STROKES, keyOf, groupEntries, frontOf, strokes, rows, resolve, closeTarget, dropStale, startPlace, WALL_ROW, sessionsOf, activeSession, groupKeys, sessionRows, sessionTarget, keyState, keyMenu, remoteMenu, sessionKeys, mergeOrder, moveTo, sortValid, edgeScroll, sortIndex, dropIndex, longestPlace } from './DeskModel.js';

const w = (id, app, over = {}) => ({ session: '', id, app, title: 'T' + id, min: false, front: false, ...over });

test('the active app has one accent stroke for the active app and two for several open windows (a minimised window counts)', () => {
  const todo = [w('a', 'todo', { front: true }), w('b', 'todo'), w('c', 'todo', { min: true })];
  const front = frontOf(todo);
  assert.deepEqual(strokes(todo, front), { accent: 2, grey: false });
  const one = [w('a', 'x', { front: true })];
  assert.deepEqual(strokes(one, frontOf(one)), { accent: 1, grey: false });
  const many = Array.from({ length: 8 }, (_, i) => w('m' + i, 'many', { front: i === 0 }));
  assert.equal(strokes(many, frontOf(many)).accent, MAX_STROKES);
  for (const n of [2, 3, 4, 5]) {
    const l = Array.from({ length: n }, (_, i) => w('k' + i, 'k', { front: i === 0 }));
    assert.equal(strokes(l, frontOf(l)).accent, 2, n + ' windows are two strokes');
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
  assert.deepEqual(sessionRows(e, 'laptop'), [{ session: 'office', current: false, front: false, min: true }, { session: 'laptop', current: true, front: false, min: false }]);
  assert.equal(sessionTarget(e, 'office', '2').id, '2');        // the one that was last in front
  assert.equal(sessionTarget(e, 'laptop', 'x').id, '1');        // it is gone: the first that is not minimised
  assert.equal(sessionTarget(e, 'office', '').id, '1');         // all minimised: the first
  assert.equal(sessionTarget(e, 'nobody', '1'), null);          // a session that is gone has no target
  assert.equal(sessionsOf(e).size, 2);
});

test('a key says idle, minimised, active or open from its windows', () => {
  const a = w('a', 'x', { front: true }), b = w('b', 'x'), c = w('c', 'y', { min: true });
  assert.deepEqual(keyState([], a), { state: 'idle', count: 0 });
  assert.deepEqual(keyState([a, b], a), { state: 'active', count: 2 });
  assert.deepEqual(keyState([c], a), { state: 'min', count: 1 });
  assert.deepEqual(keyState([b], a), { state: 'open', count: 1 });
});

test('the menu of a local key: one window titled like the app has minimise, restore or bring to front and close; else a row per window', () => {
  const one = w('a', 'todo', { title: 'Todo', front: true });
  assert.deepEqual(keyMenu([one], { name: 'Todo', pinned: true, front: one }), [{ type: 'mode', mode: 'min', ref: { session: '', id: 'a' } }, { type: 'close', ref: { session: '', id: 'a' } }, { type: 'sep' }, { type: 'pin', on: false }]);
  const min = w('a', 'todo', { title: 'Todo', min: true });
  assert.equal(keyMenu([min], { name: 'Todo' })[0].mode, 'restore');
  const back = w('a', 'todo', { title: 'Todo' });
  assert.equal(keyMenu([back], { name: 'Todo' })[0].mode, 'front');
  const titled = w('a', 'todo', { title: 'Todo · shopping', front: true }), other = w('b', 'todo', { title: 'Todo', min: true });
  const m = keyMenu([titled, other], { name: 'Todo', front: titled });
  assert.deepEqual(m.map((l) => l.type), ['row', 'row', 'sep', 'pin']);
  assert.deepEqual(m[0], { type: 'row', ref: { session: '', id: 'a' }, title: 'Todo · shopping', min: false, current: true });
  assert.equal(m[1].min, true);
  assert.deepEqual(m[3], { type: 'pin', on: true });
  assert.deepEqual(keyMenu([], { name: 'Todo' }).map((l) => l.type), ['open', 'sep', 'pin']);
  assert.deepEqual(keyMenu([titled], { name: 'Todo', front: titled }).map((l) => l.type), ['row', 'sep', 'pin'], 'a single window with another title has a row');
});

test('the menu of a remote program: rows with their session in the refs, new window under them, open when it has none, never the one-window shortcut', () => {
  const r = [w('r1', 'notes', { session: 'office', title: 'Notes' })];
  const m = keyMenu(r, { name: 'Notes', remote: true, pinned: true });
  assert.deepEqual(m.map((l) => l.type), ['row', 'sep', 'new', 'pin']);
  assert.deepEqual(m[0].ref, { session: 'office', id: 'r1' });
  assert.deepEqual(keyMenu([], { name: 'Notes', remote: true }).map((l) => l.type), ['open', 'pin']);
});

test('the menu of the remote key lists the sessions, the programs of the active one and pin', () => {
  const rows_ = [{ session: 'office', front: true }, { session: 'laptop', front: false }];
  assert.deepEqual(remoteMenu(rows_, { pinned: false, programs: true }), [{ type: 'session', session: 'office', current: true }, { type: 'session', session: 'laptop', current: false }, { type: 'sep' }, { type: 'programs' }, { type: 'pin', on: true }]);
  assert.deepEqual(remoteMenu(rows_, { pinned: true }).map((l) => l.type), ['session', 'session', 'sep', 'pin']);
});

test('the keys of a session: pins first, programs that run, the saved order wins, a pinned program that does not run has no windows', () => {
  const e = [w('a', 'files', { session: 'office' }), w('b', 'mail', { session: 'laptop' }), w('c', 'notes', { session: 'office' })];
  const k = sessionKeys(e, 'office', ['term', 'files']);
  assert.deepEqual(k.map((x) => x.app), ['term', 'files', 'notes']);
  assert.deepEqual(k.map((x) => x.list.length), [0, 1, 1]);
  assert.deepEqual(k.map((x) => x.pinned), [true, true, false]);
  assert.deepEqual(sessionKeys(e, 'office', ['term', 'files'], ['notes', 'files']).map((x) => x.app), ['notes', 'term', 'files']);
  assert.deepEqual(sessionKeys(e, '', ['term']), []);
});

test('the saved order keeps what the person arranged and puts a new key where it came', () => {
  assert.deepEqual(mergeOrder(['a', 'b', 'c'], ['c', 'a', 'b']), ['c', 'a', 'b']);
  assert.deepEqual(mergeOrder(['a', 'b', 'c'], ['c', 'x', 'a']), ['b', 'c', 'a'], 'a saved key that is gone is dropped, b stands before the next placed key');
  assert.deepEqual(mergeOrder(['a', 'n', 'b'], ['b', 'a']), ['n', 'b', 'a'], 'n stands before the next key that was placed');
  assert.deepEqual(mergeOrder(['a', 'b', 'remote'], ['b', 'a']), ['b', 'a', 'remote']);
  assert.deepEqual(mergeOrder(['n', 'a', 'b'], ['b', 'a']), ['b', 'n', 'a']);
  assert.deepEqual(mergeOrder(['a', 'b'], []), ['a', 'b']);
});

test('moving a key within a list', () => {
  assert.deepEqual(moveTo(['a', 'b', 'c', 'd'], 0, 2), ['b', 'c', 'a', 'd']);
  assert.deepEqual(moveTo(['a', 'b', 'c', 'd'], 3, 0), ['d', 'a', 'b', 'c']);
  assert.deepEqual(moveTo(['a', 'b'], 5, 0), ['a', 'b']);
});

test('a drop counts only near the bar, the bar scrolls at its ends, a key passes a neighbour past its middle', () => {
  assert.equal(sortValid(30, 500, 100, 900), true);
  assert.equal(sortValid(68, 500, 100, 900), false, 'exactly 68 px off is too far');
  assert.equal(sortValid(-70, 500, 100, 900), false);
  assert.equal(sortValid(0, 61, 100, 900), false);
  assert.equal(sortValid(0, 939, 100, 900), false);
  assert.equal(edgeScroll(105, 100, 900), -6);
  assert.equal(edgeScroll(895, 100, 900), 6);
  assert.equal(edgeScroll(500, 100, 900), 0);
  const widths = [40, 40, 40, 40];
  assert.equal(sortIndex(1, 19, widths, 4), 1, 'less than half of the next key');
  assert.equal(sortIndex(1, 23, widths, 4), 2);
  assert.equal(sortIndex(1, 70, widths, 4), 3);
  assert.equal(sortIndex(1, -30, widths, 4), 0);
  assert.equal(sortIndex(0, -300, widths, 4), 0, 'never past the first');
  assert.equal(sortIndex(2, 500, widths, 4), 3, 'never past the last');
  const boxes = [{ left: 0, width: 40 }, { left: 44, width: 40 }, { left: 88, width: 40 }];
  assert.equal(dropIndex(10, boxes), 0);
  assert.equal(dropIndex(70, boxes), 2);
  assert.equal(dropIndex(70, boxes, 0), 1, 'the key itself does not count');
});

test('a window no link opened takes the picture of the longest place that holds its path, never of the start page', () => {
  const places = ['/', '/store', '/store/installed', '/settings?tab=1', null];
  assert.equal(longestPlace('/store', places), 1);
  assert.equal(longestPlace('/store/installed?x=1', places), 2);
  assert.equal(longestPlace('/store/todo/install', places), 1);
  assert.equal(longestPlace('/settings', places), 3);
  assert.equal(longestPlace('/storex', places), -1);
  assert.equal(longestPlace('/other', places), -1);
});
