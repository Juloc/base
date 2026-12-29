// A program in a window of the desk takes over what changed at the hub (decision 1138, LookSync.js): it asks its own server, loads itself again only when the look changed, and never over something unsaved. Run by LookSyncTests in node.
import test from 'node:test';
import assert from 'node:assert/strict';
import { busy, lookAgain } from './LookSync.js';

const page = (look, fields = [], extra = {}) => ({
  documentElement: { getAttribute: () => look },
  querySelector: () => extra.guard ?? null,
  querySelectorAll: (selector) => (selector.startsWith('video') ? extra.media ?? [] : fields),
});
const run = async (doc, answers) => {
  const did = [];
  await lookAgain({ doc, get: async () => answers.shift() ?? null, wait: async () => {}, reload: () => did.push('reload'), later: () => did.push('later') });
  return did;
};

test('a page of nobody of the hub asks nothing', async () => {
  assert.deepEqual(await run(page(null), ['en']), []);
});

test('the change may arrive late: it asks again and then loads again', async () => {
  assert.deepEqual(await run(page('en'), ['en', null, 'de']), ['reload']);
});

test('no change, no load', async () => {
  assert.deepEqual(await run(page('en'), ['en', 'en', 'en', 'en', 'en', 'en', 'de']), []);
});

test('something typed waits for the next press', async () => {
  const typed = { type: 'text', value: 'half a sentence', defaultValue: '' };
  assert.equal(busy(page('en', [typed])), true);
  assert.deepEqual(await run(page('en', [typed]), ['de']), ['later']);
});

test('what counts as unsaved', () => {
  assert.equal(busy(page('en', [{ type: 'hidden', value: 'a', defaultValue: '' }, { type: 'search', value: 'x', defaultValue: '' }, { type: 'text', value: 'x', defaultValue: 'x' }])), false);
  assert.equal(busy(page('en', [{ type: 'text', value: 'x', defaultValue: '', form: { hasAttribute: () => true } }])), false);
  assert.equal(busy(page('en', [], { media: [{ paused: false }] })), true);
  assert.equal(busy(page('en', [], { guard: {} })), true);
});
