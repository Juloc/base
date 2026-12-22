// The question before an edit is left, and the forms that save at once (decision 877): what counts as unsaved, what leaves the page, what counts as saved, and putting the old values back.
import test from 'node:test';
import assert from 'node:assert/strict';
import { unsaved, leaves, valuesOf } from './LeaveGuard.mjs';
import { saved, remember, restore } from './AutoSave.mjs';

test('an unchanged form and a form being sent never ask', () => {
  assert.equal(unsaved({ marked: false, first: 'a', now: 'a', sent: false }), false);
  assert.equal(unsaved({ marked: false, first: undefined, now: 'b', sent: false }), false);
  assert.equal(unsaved({ marked: false, first: 'a', now: 'b', sent: true }), false);
  assert.equal(unsaved({ marked: true, first: 'a', now: 'a', sent: true }), false);
});

test('a changed form, and one the server showed again, ask', () => {
  assert.equal(unsaved({ marked: false, first: 'a', now: 'b', sent: false }), true);
  assert.equal(unsaved({ marked: true, first: undefined, now: 'a', sent: false }), true);
});

test('a file counts by its name and size', () => {
  assert.notEqual(valuesOf([['f', { name: '', size: 0 }]]), valuesOf([['f', { name: 'a.txt', size: 3 }]]));
});

const link = (attributes) => ({ getAttribute: (n) => attributes[n] ?? null, hasAttribute: (n) => n in attributes });
const click = { button: 0 };

test('a link of the page leaves; an anchor, a new tab, a download and a modified click do not', () => {
  assert.equal(leaves(link({ href: '/items' }), click), true);
  assert.equal(leaves(link({ href: '#main' }), click), false);
  assert.equal(leaves(link({ href: '/a', target: '_blank' }), click), false);
  assert.equal(leaves(link({ href: '/a', download: '' }), click), false);
  assert.equal(leaves(link({ href: '/a' }), { button: 0, ctrlKey: true }), false);
  assert.equal(leaves(link({ href: '/a' }), { button: 1 }), false);
});

test('only an empty 204 that says so is saved', () => {
  assert.equal(saved(204, '1'), true);
  for (const [status, header] of [[204, null], [200, '1'], [0, null], [403, null], [422, null], [303, '1']]) assert.equal(saved(status, header), false);
});

test('a failed save puts the old values back', () => {
  const box = { name: 'on', type: 'checkbox', checked: false, value: '1' };
  const text = { name: 'from', type: 'text', value: '22:00' };
  const select = { name: 'zone', type: 'select-one', value: 'a', options: [{ selected: true }, { selected: false }] };
  const kept = remember({ elements: [box, text, select, { name: 'go', type: 'submit', value: 'x' }] });
  box.checked = true; text.value = '23:00'; select.options[0].selected = false; select.options[1].selected = true;
  restore(kept);
  assert.equal(box.checked, false);
  assert.equal(text.value, '22:00');
  assert.deepEqual(select.options.map((o) => o.selected), [true, false]);
  assert.equal(kept.length, 3);
});
