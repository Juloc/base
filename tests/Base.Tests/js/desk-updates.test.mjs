// What the desk takes from its server's answer about updates (decision 903): fixed types only, everything else is left out.
import test from 'node:test';
import assert from 'node:assert/strict';
import { clean } from './DeskUpdates.mjs';

test('a plain answer', () => {
  assert.deepEqual(clean({ count: 3, running: 0.4, self: null }), { count: 3, running: 40, self: null });
  assert.deepEqual(clean({ count: 1, running: null, self: { from: '1.0.1', to: '1.0.2', step: 3, fraction: 0.625, done: false } }),
    { count: 1, running: null, self: { from: '1.0.1', to: '1.0.2', step: 3, fraction: 63, done: false } });
});

test('wrong types and values outside their range do no harm', () => {
  assert.equal(clean(null), null);
  assert.equal(clean('x'), null);
  assert.deepEqual(clean({}), { count: 0, running: null, self: null });
  assert.deepEqual(clean({ count: -4, running: 'half', self: 'yes' }), { count: 0, running: null, self: null });
  assert.deepEqual(clean({ count: 5000, running: 7, self: { step: 99, fraction: -1, done: 'yes', to: 'v'.repeat(80) } }),
    { count: 999, running: 100, self: { from: '', to: 'v'.repeat(40), step: 4, fraction: 0, done: false } });
});
