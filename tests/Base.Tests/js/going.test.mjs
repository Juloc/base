import assert from 'node:assert/strict';
import { test } from 'node:test';
import { counts } from './Going.mjs';

const nav = { framed: true, installed: false, hashChange: false, sameDocument: false, download: null, url: 'https://app.example.com/b' };

test('another page counts in a frame and in an installed app, not in a plain tab', () => {
  assert.equal(counts(nav), true);
  assert.equal(counts({ ...nav, framed: false, installed: true }), true);
  assert.equal(counts({ ...nav, framed: false }), false);
});

test('what stays on the page does not count', () => {
  assert.equal(counts({ ...nav, hashChange: true }), false);
  assert.equal(counts({ ...nav, sameDocument: true }), false);
  assert.equal(counts({ ...nav, download: '' }), false);
  assert.equal(counts({ ...nav, download: 'a.pdf' }), false);
  for (const url of ['mailto:a@example.com', 'javascript:void 0', 'blob:https://app.example.com/1']) assert.equal(counts({ ...nav, url }), false);
});
