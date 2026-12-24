import { test } from 'node:test';
import assert from 'node:assert/strict';
import { initial, choose, suggest, view, quickDay } from './WhenPickPlan.js';

const TODAY = '2026-12-24';   // a Thursday

test('a suggestion shows without being posted', () => {
  const shown = view(suggest(initial(), { day: '2026-12-25', time: '18:00' }), TODAY);
  assert.deepEqual(shown, { day: { value: '2026-12-25', posted: false }, time: { value: '18:00', posted: false } });
});

test('a choice by hand is posted and wins over later suggestions', () => {
  let s = suggest(initial(), { day: '2026-12-25' });
  s = choose(s, 'day', '2026-12-28');
  s = suggest(s, { day: '2026-12-31', time: '09:00' });
  const shown = view(s, TODAY);
  assert.deepEqual(shown.day, { value: '2026-12-28', posted: true });
  assert.deepEqual(shown.time, { value: '09:00', posted: false });
});

test('clearing by hand is a choice', () => {
  let s = choose(suggest(initial(), { day: '2026-12-25' }), 'day', '');
  s = suggest(s, { day: '2026-12-26' });
  assert.deepEqual(view(s, TODAY).day, { value: '', posted: true });
});

test('a time without a day shows today and does not post it', () => {
  const shown = view(choose(initial(), 'time', '18:00'), TODAY);
  assert.deepEqual(shown.day, { value: TODAY, posted: false });
  assert.deepEqual(shown.time, { value: '18:00', posted: true });
});

test('what the server wrote counts as chosen', () => {
  const s = suggest(initial('2026-12-30', ''), { day: '2026-12-25' });
  assert.deepEqual(view(s, TODAY).day, { value: '2026-12-30', posted: true });
});

test('the weekend is the next Saturday', () => {
  assert.equal(quickDay('today', TODAY), TODAY);
  assert.equal(quickDay('tomorrow', '2026-12-31'), '2027-01-01');
  assert.equal(quickDay('weekend', TODAY), '2026-12-26');
  assert.equal(quickDay('weekend', '2026-12-26'), '2027-01-02');   // a Saturday: the next one
  assert.equal(quickDay('weekend', '2026-12-27'), '2027-01-02');   // a Sunday
});
