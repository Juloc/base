// The drag helper's pure steps and the place of an anchored popover (decision 817); run by TaskPartsTests in node on copies of Drag.js and Anchored.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { crossed, held, SLOP, TOUCH_SLOP, HOLD } from './Drag.js';
import { place, MARGIN, GAP } from './Anchored.js';

test('a mouse drag starts after the slop, a finger holds while it stays within the touch slop', () => {
  assert.equal(crossed({ x: 0, y: 0 }, { x: SLOP - 1, y: 0 }), false);
  assert.equal(crossed({ x: 0, y: 0 }, { x: 3, y: 3 }), true);
  assert.equal(held({ x: 0, y: 0 }, { x: TOUCH_SLOP, y: 0 }), true);
  assert.equal(held({ x: 0, y: 0 }, { x: TOUCH_SLOP + 1, y: 0 }), false);
  assert.ok(HOLD >= 300 && HOLD < 500, 'the long press is shorter than the 500 ms of a context menu');
});

const view = { w: 1000, h: 700 };

test('a panel opens above its button, aligned to the end, and stays inside the window', () => {
  const at = { left: 900, right: 960, top: 640, bottom: 690, width: 60 };
  const p = place(at, { w: 300, h: 200 }, view, 'above', 'end');
  assert.equal(p.left, 660);
  assert.equal(p.top, 640 - GAP - 200);
  const edge = place({ left: 980, right: 1000, top: 640, bottom: 690, width: 20 }, { w: 300, h: 200 }, view, 'above', 'end');
  assert.ok(edge.left + 300 <= view.w - MARGIN);
  const tall = place(at, { w: 300, h: 900 }, view, 'above', 'end');
  assert.equal(tall.top, MARGIN);
});

test('start and centre alignment, and under the button', () => {
  const at = { left: 100, right: 160, top: 10, bottom: 50, width: 60 };
  assert.equal(place(at, { w: 200, h: 100 }, view, 'below', 'start').left, 100);
  assert.equal(place(at, { w: 200, h: 100 }, view, 'below', 'center').left, 30);
  assert.equal(place(at, { w: 200, h: 100 }, view, 'below', 'start').top, 50 + GAP);
  assert.equal(place({ left: 0, right: 10, top: 10, bottom: 50, width: 10 }, { w: 200, h: 100 }, view, 'below', 'center').left, MARGIN);
});
