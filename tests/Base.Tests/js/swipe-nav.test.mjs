import test from 'node:test';
import assert from 'node:assert/strict';
import { swipeStep, mayStart } from './SwipeNav.js';

test('only a quick, clearly sideways move is a step', () => {
  assert.equal(swipeStep(-80, 5, 200), 1);
  assert.equal(swipeStep(80, -5, 200), -1);
  assert.equal(swipeStep(40, 0, 200), 0);       // too short
  assert.equal(swipeStep(80, 60, 200), 0);      // too steep
  assert.equal(swipeStep(80, 0, 900), 0);       // a long press that drags
});

test('a start at the edge, on a field or in a sideways scroller is left alone', () => {
  const style = (el) => ({ overflowX: el.overflowX ?? 'visible' });
  const el = (extra = {}, parent = null) => ({ scrollWidth: 100, clientWidth: 100, matches: () => false, parentElement: parent, ...extra });
  const area = el();
  const plain = el({}, area);
  assert.equal(mayStart(100, plain, area, 375, style), true);
  assert.equal(mayStart(10, plain, area, 375, style), false);
  assert.equal(mayStart(360, plain, area, 375, style), false);
  assert.equal(mayStart(100, el({ matches: () => true }, area), area, 375, style), false);
  assert.equal(mayStart(100, el({}, el({ scrollWidth: 300, overflowX: 'auto' }, area)), area, 375, style), false);
  assert.equal(mayStart(100, el({ scrollWidth: 300, overflowX: 'hidden' }, area), area, 375, style), true);
});
