import { test } from 'node:test';
import assert from 'node:assert/strict';
import { MIDDLE, OUTER, INNER, parse, format, hourAt, minuteAt, hourPlace, minutePlace, step, typed, startOf } from './ClockPlan.js';

const from = ({ x, y }) => [x - MIDDLE, y - MIDDLE];

test('every hour and every minute is found again from its place', () => {
  for (let h = 0; h < 24; h++) assert.equal(hourAt(...from(hourPlace(h))), h);
  for (let m = 0; m < 60; m++) assert.equal(minuteAt(...from(minutePlace(m))), m);
});

test('twelve o\'clock is 12 outside and 00 inside', () => {
  assert.equal(hourAt(0, -OUTER), 12);
  assert.equal(hourAt(0, -INNER), 0);
  assert.equal(hourAt(0, INNER), 18);
  assert.equal(minuteAt(1, -OUTER), 0);
});

test('a value is HH:mm or nothing', () => {
  assert.deepEqual(parse('07:05'), { hour: 7, minute: 5 });
  assert.equal(parse(''), null);
  assert.equal(parse('24:00'), null);
  assert.equal(format(7, 5), '07:05');
  assert.deepEqual(startOf(new Date(2026, 0, 1, 23, 40)), { hour: 0, minute: 0 });
  assert.equal(step(0, -1, 60), 59);
});

test('typed 0705: two digits each, and a first digit that is too big ends at once', () => {
  let r = typed('', '0', 23);
  assert.equal(r.done, false);
  r = typed(r.text, '7', 23);
  assert.deepEqual([r.value, r.done], [7, true]);
  r = typed('', '0', 59);
  r = typed(r.text, '5', 59);
  assert.deepEqual([r.value, r.done], [5, true]);
  assert.deepEqual([typed('', '9', 23).value, typed('', '9', 23).done], [9, true]);
  assert.equal(typed('2', '9', 23).value, 9);
});
