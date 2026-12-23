import assert from 'node:assert/strict';
import { test } from 'node:test';
import { minutesOf, clockOf, dayOf, isoOf, lengthOf, follow } from './WhenRow.mjs';

const D = dayOf('2026-12-22');
const one = (from, to, extra = {}) => ({ day: D, last: D, from: minutesOf(from), to: minutesOf(to), many: false, ...extra });

test('a typed time', () => {
  for (const t of ['1830', '18:30', '18.30']) assert.equal(minutesOf(t), 1110);
  assert.equal(minutesOf('18'), 1080);
  assert.equal(minutesOf('930'), 570);
  for (const t of ['', '24', '1860', 'x', '123456']) assert.equal(minutesOf(t), null);
  assert.equal(clockOf(5), '00:05');
  assert.equal(isoOf(D), '2026-12-22');
});

test('the end moves along with the start and keeps the length', () => {
  const was = one('18:00', '19:30');
  const next = follow({ ...was, from: minutesOf('20:00') }, was, 'from', lengthOf(was));
  assert.deepEqual(next, { last: D, to: minutesOf('21:30'), many: false });
});

test('past midnight the last day follows, and back again', () => {
  const was = one('18:00', '19:00');
  const length = lengthOf(was);
  const night = follow({ ...was, from: minutesOf('23:30') }, was, 'from', length);
  assert.deepEqual(night, { last: D + 1, to: 30, many: true });
  const late = { ...was, from: minutesOf('23:30'), ...night };
  const early = follow({ ...late, from: minutesOf('10:00') }, late, 'from', lengthOf(late, length));
  assert.deepEqual(early, { last: D, to: minutesOf('11:00'), many: false });
});

test('an end typed before the start is the next day; typed after it again, the same day', () => {
  const was = one('22:00', '23:00');
  const night = follow({ ...was, to: minutesOf('1:00') }, was, 'to', lengthOf(was));
  assert.deepEqual(night, { last: D + 1, to: 60, many: true });
  const late = { ...was, ...night };
  assert.deepEqual(follow({ ...late, to: minutesOf('23:30') }, late, 'to', lengthOf(late)), { last: D, to: minutesOf('23:30'), many: false });
});

test("the person's change of the end sets the new length", () => {
  const was = one('09:00', '10:00');
  const longer = { ...was, to: minutesOf('12:00') };
  const length = lengthOf(longer, lengthOf(was));
  assert.equal(follow({ ...longer, from: minutesOf('13:00') }, longer, 'from', length).to, minutesOf('16:00'));
});

test('another day moves the last day with it, also over several days and for a whole day', () => {
  const was = one('09:00', '10:00', { last: D + 2, many: true });
  const next = follow({ ...was, day: D + 5 }, was, 'day', lengthOf(was), true);
  assert.deepEqual(next, { last: D + 7, to: was.to, many: true });
});

test('a last day that was never chosen stays empty when the day is chosen', () => {
  const was = one('09:00', '10:00', { day: null, last: null, many: true });
  assert.equal(follow({ ...was, day: D }, was, 'day', lengthOf(was)).last, null);
});

test('several days keep their days when a time changes; switching it off is one day', () => {
  const was = one('09:00', '10:00', { last: D + 2, many: true });
  assert.equal(follow({ ...was, to: minutesOf('08:00') }, was, 'to', lengthOf(was)).last, D + 2);
  assert.equal(follow({ ...was, many: false }, was, 'many', lengthOf(was)).last, D);
});

test('a time that cannot be read moves nothing', () => {
  const was = one('09:00', '10:00');
  assert.deepEqual(follow({ ...was, from: null }, was, 'from', lengthOf(was)), { last: D, to: was.to, many: false });
});
