import assert from 'node:assert/strict';
import { test } from 'node:test';
import { read, write, average } from './EntryFields.mjs';

test('a typed score', () => {
  assert.equal(read('8,2'), 8.2);
  assert.equal(read(' 8.2 '), 8.2);
  assert.equal(read(''), 0);
  assert.ok(Number.isNaN(read('eight')));
  assert.equal(write(8.2, 'de'), '8,2');
  assert.equal(write(8.2, 'en'), '8.2');
  assert.equal(write(0, 'de'), '');
});

test('the average', () => {
  assert.equal(average(['8', '7,5', '', '9'], 0.1), 8.2);
  assert.equal(average(['8', 'x', '0'], 0.1), 8);
  assert.equal(average(['', '0'], 0.1), null);
  assert.equal(average(['6,65'], 0.1), 6.7);
});
