// What <b-job-key> decides without a page (decision 995).
import test from 'node:test';
import assert from 'node:assert/strict';
import { asks, pressable, retryMs, announces, ended, GONE_AFTER_MS, GONE_RETRY_MS } from './JobKeyPlan.mjs';

test('a key asks only for an unfinished job with a source, and only without a working stream', () => {
  const key = { state: 'running', source: '/p', stream: '/s', lost: false };
  assert.equal(asks(key), false);
  assert.equal(asks({ ...key, lost: true }), true);
  assert.equal(asks({ ...key, stream: undefined }), true);
  assert.equal(asks({ ...key, stream: undefined, state: 'done' }), false);
  assert.equal(asks({ ...key, stream: undefined, source: undefined }), false);
  assert.equal(asks({ ...key, lost: true, state: 'waiting' }), true);
});

test('only a ready or a failed key is pressed, so a second press does nothing', () => {
  for (const state of ['ready', 'failed']) assert.equal(pressable(state), true);
  for (const state of ['starting', 'running', 'waiting', 'done', 'back', 'locked']) assert.equal(pressable(state), false);
});

test('a server that is away is asked slower, and after minutes quietly', () => {
  assert.deepEqual([1, 2, 3, 4, 9].map((n) => retryMs(n)), [1000, 2000, 4000, 8000, 15000]);
  assert.equal(retryMs(1, { hidden: true }), 10000);
  assert.equal(retryMs(20, { awayMs: GONE_AFTER_MS }), GONE_RETRY_MS);
  assert.ok(GONE_AFTER_MS > 3 * 60000);
});

test('a screen reader hears the start, the end and a fault, never a percent', () => {
  assert.equal(announces('ready', 'starting'), true);
  assert.equal(announces('starting', 'running'), false);
  assert.equal(announces('running', 'running'), false);
  assert.equal(announces('running', 'done'), true);
  assert.equal(announces('running', 'failed'), true);
  assert.equal(ended('running', 'done'), true);
  assert.equal(ended('done', 'done'), false);
});
