import { test } from 'node:test';
import assert from 'node:assert/strict';
import { shown, headState } from './PickMatch.js';

const tree = [{ name: 'Food', parent: -1 }, { name: 'Groceries', parent: 0 }, { name: 'Bread', parent: 1 }, { name: 'Home', parent: -1 }, { name: 'Grün', parent: 3 }];

test('a hit deep down shows the rows over it, and only those', () => assert.deepEqual(shown(tree, 'brea'), [true, true, true, false, false]));
test('the name of a row that holds others shows all of them', () => assert.deepEqual(shown(tree, ' food '), [true, true, true, false, false]));
test('marks and case do not matter; nothing typed shows everything', () => {
  assert.deepEqual(shown(tree, 'GRUN'), [false, false, false, true, true]);
  assert.deepEqual(shown(tree, ''), [true, true, true, true, true]);
});
test('the box over some boxes', () => {
  const box = (checked, partly = false) => ({ checked, partly });
  assert.deepEqual(headState([box(true), box(true)]), { checked: true, indeterminate: false });
  assert.deepEqual(headState([box(true), box(false)]), { checked: true, indeterminate: true });
  assert.deepEqual(headState([box(true, true)]), { checked: true, indeterminate: true });
  assert.deepEqual(headState([box(false), box(false)]), { checked: false, indeterminate: false });
});
