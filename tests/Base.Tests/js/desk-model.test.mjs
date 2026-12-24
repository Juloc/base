// The taskbar's model (decision 819): the strokes of a key, the rows of the window list, what the X closes, and what is dropped as stale. Run by DeskTaskbarTests in node on a copy of DeskModel.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { MAX_STROKES, keyOf, groupEntries, frontOf, strokes, rows, resolve, closeTarget, startPlace, WALL_ROW, keyState, keyMenu, mergeOrder, moveTo, sortValid, edgeScroll, sortIndex, dropIndex, menuTab, longestPlace, keyInput, nextOf, windowMenu, peekKey, peekWidth } from './DeskModel.js';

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

test('a new window opens under the wall row, cascades, and stays inside the work area', () => {
  const first = startPlace(0, 816);
  assert.ok(Math.abs(first.y * 816 - WALL_ROW) < 1, 'the first window starts at the end of the row');
  assert.ok(startPlace(1, 816).y > first.y && startPlace(1, 816).x > first.x);
  assert.equal(startPlace(6, 816).y, first.y, 'the cascade starts again after six');
  for (let n = 0; n < 12; n++) { const p = startPlace(n, 816); assert.ok(p.y + p.h <= 1, 'inside at ' + n); }
  assert.ok(startPlace(0, 300).y <= 0.3, 'a low screen does not push it down');
});

const r = (session, id, app, over = {}) => w(id, app, { session, ...over });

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

test('Tab goes round inside a menu of the taskbar', () => {
  assert.equal(menuTab(3, 2, false), 0, 'past the last row: the first');
  assert.equal(menuTab(3, 0, true), 2, 'before the first row: the last');
  assert.equal(menuTab(3, -1, true), 2, 'back from the menu itself: the last');
  assert.equal(menuTab(3, -1, false), -1, 'the browser steps from the menu into it');
  assert.equal(menuTab(3, 1, false), -1);
  assert.equal(menuTab(3, 1, true), -1);
  assert.equal(menuTab(0, -1, false), -1);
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

// ---- the inputs on an app's key (decision 993): every cell of the table of the taskbar ----

const none = { count: 0 }, one = { count: 1 }, oneFront = { count: 1, front: true }, many = { count: 3 }, manyFront = { count: 3, front: true };
const table = [
  // input                                            no window   one (behind) one (in front) several   several (one in front)
  ['click', { kind: 'click' },                        'launch',   'front',     'minimise',    'peek',    'peek'],
  ['hover (mouse)', { kind: 'hover' },                'none',     'peek',      'peek',        'peek',    'peek'],
  ['hover (finger)', { kind: 'hover', mouse: false }, 'none',     'none',      'none',        'none',    'none'],
  ['tap', { kind: 'click', mouse: false },            'launch',   'front',     'minimise',    'peek',    'peek'],
  ['middle click', { kind: 'middle' },                'launch',   'new',       'new',         'new',     'new'],
  ['Shift+click', { kind: 'click', shift: true },     'launch',   'new',       'new',         'new',     'new'],
  ['Ctrl+click', { kind: 'click', ctrl: true },       'launch',   'front',     'front',       'next',    'next'],
  ['right click', { kind: 'context' },                'menu',     'menu',      'menu',        'menu',    'menu'],
  ['long press', { kind: 'longpress', mouse: false }, 'menu',     'menu',      'menu',        'menu',    'menu'],
  ['Shift+right click', { kind: 'context', shift: true }, 'menu', 'winmenu',   'winmenu',     'winmenu', 'winmenu'],
];

test('the table of inputs: every input on a key with none, one or several windows', () => {
  for (const [name, event, ...cells] of table) {
    [none, one, oneFront, many, manyFront].forEach((state, i) => assert.equal(keyInput(event, state), cells[i], name + ', ' + JSON.stringify(state)));
  }
});

test('the preview and the inputs: a second click closes what a click opened, a click keeps what hovering opened, a neighbour takes over at once', () => {
  assert.equal(keyInput({ kind: 'click' }, { ...many, peek: 'click' }), 'unpeek');
  assert.equal(keyInput({ kind: 'click' }, { ...many, peek: 'hover' }), 'peek');
  assert.equal(keyInput({ kind: 'click' }, { ...many, other: true }), 'peek');
  assert.equal(keyInput({ kind: 'click' }, { ...oneFront, peek: 'hover' }), 'minimise');
  assert.equal(keyInput({ kind: 'hover' }, { ...many, peek: 'hover' }), 'none');
  assert.equal(keyInput({ kind: 'hover' }, { ...one, other: true }), 'peek');
  assert.equal(keyInput({ kind: 'hover' }, { ...none, other: true }), 'unpeek');
});

test('Ctrl+click goes round the windows of the app', () => {
  const l = ['a', 'b', 'c'];
  assert.equal(nextOf(l, 'a'), 'b');
  assert.equal(nextOf(l, 'c'), 'a');
  assert.equal(nextOf(l, null), 'a');
  assert.equal(nextOf([], null), null);
});

test('the menu of the windows: restore, minimise, close, for all when there are several, and a line that would change nothing is off', () => {
  assert.deepEqual(windowMenu([{ min: false }]).map((l) => [l.act, l.many, l.off]), [['restore', false, true], ['min', false, false], ['close', false, false]]);
  assert.equal(windowMenu([{ big: true }])[0].off, false);
  assert.deepEqual(windowMenu([{ min: true }, { min: false, big: true }]).map((l) => [l.many, l.off]), [[true, false], [true, false], [true, false]]);
  assert.equal(windowMenu([{}, { big: true }])[0].off, true);
  assert.equal(windowMenu([{ min: true }, { min: true }])[1].off, true);
});

test('the keys of the preview go round, choose, close one card and leave', () => {
  assert.deepEqual(peekKey('ArrowRight', 2, 3), { act: 'move', to: 0 });
  assert.deepEqual(peekKey('ArrowLeft', 0, 3), { act: 'move', to: 2 });
  assert.deepEqual(peekKey('ArrowLeft', -1, 3), { act: 'move', to: 2 });
  assert.deepEqual(peekKey('ArrowDown', -1, 3), { act: 'move', to: 0 });
  assert.deepEqual(peekKey('End', 0, 3), { act: 'move', to: 2 });
  assert.deepEqual(peekKey('Enter', 1, 3), { act: 'choose' });
  assert.equal(peekKey('Enter', -1, 3), null);
  assert.deepEqual(peekKey('Delete', 1, 3), { act: 'close' });
  assert.deepEqual(peekKey('Escape', -1, 0), { act: 'leave' });
  assert.equal(peekKey('a', 0, 3), null);
});

test('the cards are 220 wide, smaller down to 150, then a list', () => {
  assert.equal(peekWidth(2, 1400), 220);
  assert.equal(peekWidth(8, 1400), 168);
  assert.equal(peekWidth(10, 1400), 0);
  assert.equal(peekWidth(10, 2500), 220);
});
