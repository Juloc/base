// A form with a field named "method" is still sent the way it says.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { methodOf } from './dom.js';

const form = (method, field) => ({ getAttribute: (n) => (n === 'method' ? method : null), method: field });
test('the method comes from the attribute, not from a field of that name', () => {
  assert.equal(methodOf(form('post', { name: 'method' })), 'post');
  assert.equal(methodOf(form('POST', 'post')), 'post');
  assert.equal(methodOf(form(null, 'get')), 'get');
  assert.equal(methodOf(form('dialog', 'dialog')), 'get');
});
