// Where an open list stands for its key (menu-at.js, spot): the last row of a card, the lower edge, scrolled, a dialog. The list is in the top layer, so only the window counts, never the card or the dialog round the key.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spot } from './menu-at.mjs';

const key = (left, top, size = 32) => ({ left, top, right: left + size, bottom: top + size, width: size, height: size });
const window1 = { width: 1440, floor: 900 };

test('under its key, right edges together', () => {
  assert.deepEqual(spot({ key: key(1000, 100), w: 220, h: 200, ...window1 }), { up: false, max: null, left: 812, top: 138 });
});

test('the last row at the lower edge opens upwards', () => {
  const at = spot({ key: key(1000, 850), w: 220, h: 200, ...window1 });
  assert.equal(at.up, true);
  assert.equal(at.top, 850 - 6 - 200);
});

test('the phone navigation is the lower edge', () => {
  assert.equal(spot({ key: key(300, 600), w: 220, h: 120, width: 375, floor: 700 }).up, true);
});

test('8 px to every edge', () => {
  assert.equal(spot({ key: key(0, 100), w: 220, h: 100, ...window1 }).left, 8);
  assert.equal(spot({ key: key(1420, 100), w: 220, h: 100, ...window1 }).left, 1440 - 220 - 8);
  assert.equal(spot({ key: key(20, 100), w: 220, h: 100, start: true, ...window1 }).left, 20);
});

test('a list taller than both sides scrolls in the wider one', () => {
  const at = spot({ key: key(500, 300), w: 220, h: 900, ...window1 });
  assert.equal(at.up, false);
  assert.equal(at.max, 900 - 8 - 332 - 6);
  assert.ok(at.top + at.max <= 900 - 8);
  const high = spot({ key: key(500, 700), w: 220, h: 900, ...window1 });
  assert.equal(high.up, true);
  assert.equal(high.top, 8);
});

test('after a scroll it is at the key again', () => {
  const before = spot({ key: key(500, 400), w: 220, h: 200, ...window1 }), after = spot({ key: key(500, 250), w: 220, h: 200, ...window1 });
  assert.equal(before.top - after.top, 150);
});

test('a split button opens above, below when asked or when above has no room', () => {
  const k = { left: 100, top: 400, right: 260, bottom: 448, width: 160, height: 48 };
  assert.equal(spot({ key: k, w: 176, h: 120, split: true, ...window1 }).up, true);
  assert.equal(spot({ key: k, w: 176, h: 120, split: true, below: true, ...window1 }).up, false);
  assert.equal(spot({ key: { ...k, top: 20, bottom: 68 }, w: 176, h: 120, split: true, ...window1 }).up, false);
});
