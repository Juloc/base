// The rules of the free grid (decision 900): place() pushes what a drop covers to the nearest free cells of its size, same page first, then the next; settle() is the default arrangement. Run by DeskGridTests in node on a copy of DeskGrid.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { place, settle, overlaps, clamp, sizeQuery } from './DeskGrid.js';

const it = (id, col, row, w = 1, h = 1, kind = 'app', page = 0) => ({ id, page, col, row, w, h, kind });
const at = (list, id) => { const i = list.find((x) => x.id === id); return [i.page, i.col, i.row]; };
const clean = (list) => list.every((a, n) => list.every((b, m) => n === m || !overlaps(a, b)));

test('an item dropped on an empty cell moves there and nothing else moves', () => {
  const r = place([it('a', 0, 0), it('b', 3, 3)], it('a', 2, 1), 4, 4);
  assert.deepEqual(at(r, 'a'), [0, 2, 1]);
  assert.deepEqual(at(r, 'b'), [0, 3, 3]);
});

test('what the drop covers goes to the nearest free cell, the dropped item takes the cell', () => {
  const r = place([it('a', 0, 0), it('b', 1, 0), it('x', 3, 3)], it('x', 0, 0), 4, 4);
  assert.deepEqual(at(r, 'x'), [0, 0, 0]);
  assert.deepEqual(at(r, 'a'), [0, 0, 1]);          // the nearest free cell of where it was: below
  assert.deepEqual(at(r, 'b'), [0, 1, 0]);          // not covered, stays
  assert.ok(clean(r));
});

test('a widget dropped on icons pushes each of them out, and nothing overlaps', () => {
  const icons = [it('a', 0, 0), it('b', 1, 0), it('c', 0, 1), it('d', 1, 1)];
  const r = place([...icons, it('w', 3, 3, 2, 2, 'widget')], it('w', 0, 0, 2, 2, 'widget'), 6, 6);
  assert.deepEqual(at(r, 'w'), [0, 0, 0]);
  for (const id of 'abcd') assert.ok(!overlaps(r.find((x) => x.id === id), r.find((x) => x.id === 'w')), id);
  assert.ok(clean(r));
});

test('an icon dropped on a widget pushes the widget to the nearest free place of its size', () => {
  const r = place([it('w', 0, 0, 2, 2, 'widget'), it('a', 4, 4)], it('a', 1, 1), 6, 6);
  assert.deepEqual(at(r, 'a'), [0, 1, 1]);
  assert.ok(clean(r));
  const w = r.find((x) => x.id === 'w');
  assert.equal(w.w * w.h, 4);
});

test('with no room on the page the pushed item goes to the next page; with no page left the drop is refused', () => {
  const full = [it('a', 0, 0), it('b', 1, 0)];
  const r = place(full, it('w', 0, 0, 2, 1, 'widget'), 2, 1, 3);
  assert.deepEqual(at(r, 'a'), [1, 0, 0]);
  assert.deepEqual(at(r, 'b'), [1, 1, 0]);
  assert.equal(place(full, it('w', 0, 0, 2, 1, 'widget'), 2, 1, 1), null);
});

test('a size is kept inside the grid and the box inside it', () => {
  const c = clamp(it('w', 5, 5, 9, 9, 'widget'), 4, 3);
  assert.deepEqual([c.w, c.h, c.col, c.row], [4, 3, 0, 0]);
  assert.deepEqual(at(place([], it('a', 9, 9), 4, 4), 'a'), [0, 3, 3]);
});

test('a widget as big as the area is possible', () => {
  const r = place([it('a', 1, 1)], it('w', 0, 0, 4, 4, 'widget'), 4, 4, 2);
  assert.deepEqual(at(r, 'a'), [1, 1, 1]);
});

test('the wall: widgets at the top right, the icons in one centred row at the top', () => {
  const none = (id, kind = 'app', w = 1, h = 1) => ({ id, kind, w, h, page: 0, col: null, row: null });
  const r = settle([none('a'), none('b'), none('c'), none('w', 'widget', 4, 2)], 12, 6, 1, false);
  assert.deepEqual(at(r, 'w'), [0, 8, 0]);
  assert.deepEqual(['a', 'b', 'c'].map((id) => at(r, id)[2]), [0, 0, 0]);
  const cols = ['a', 'b', 'c'].map((id) => at(r, id)[1]);
  assert.deepEqual(cols, [2, 3, 4]);          // three icons centred in the eight columns left of the widget
  assert.ok(clean(r));
});

test('the phone: widgets first, then the icons in reading order, filling pages', () => {
  const none = (id, kind = 'app', w = 1, h = 1) => ({ id, kind, w, h, page: 0, col: null, row: null });
  const r = settle([none('a'), none('b'), none('c'), none('d'), none('e'), none('w', 'widget', 4, 2)], 4, 3, 3, true);
  assert.deepEqual(at(r, 'w'), [0, 0, 0]);
  assert.deepEqual(['a', 'b', 'c', 'd', 'e'].map((id) => at(r, id)), [[0, 0, 2], [0, 1, 2], [0, 2, 2], [0, 3, 2], [1, 0, 0]]);
});

test('an item that already has a cell keeps it; one that would overlap is placed by the default', () => {
  const r = settle([it('a', 1, 1), it('b', 1, 1), { ...it('c', 0, 0), col: null, row: null }], 4, 4, 1, false);
  assert.deepEqual(at(r, 'a'), [0, 1, 1]);
  assert.ok(clean(r));
  assert.equal(r.length, 3);
});

test('a widget is asked for in the word an old app knows and in its cells', () => {
  assert.deepEqual([[2, 2], [4, 2], [4, 4], [3, 1], [6, 5]].map(([w, h]) => sizeQuery(w, h)), ['?size=1x1&cells=2x2', '?size=2x1&cells=4x2', '?size=2x2&cells=4x4', '?size=1x1&cells=3x1', '?size=2x2&cells=6x5']);
});
