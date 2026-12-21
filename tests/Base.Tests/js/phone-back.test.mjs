// The order of the phone's Back (decision 851), run by PhoneBackTests in node: PhoneBack.mjs is a copy of Components/DeskFrame/PhoneBack.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { backStep } from './PhoneBack.mjs';

test('an open panel closes first, before anything under it', () => {
  assert.equal(backStep({ panels: 1, editing: true, mode: 'sw-app', page: true }), 'panel');
  assert.equal(backStep({ panels: 2 }), 'panel');
});

test('then the editing of the home screen ends', () => {
  assert.equal(backStep({ editing: true, mode: 'sw-cards' }), 'edit');
});

test('then the open apps close', () => {
  assert.equal(backStep({ mode: 'sw-cards' }), 'cards');
  assert.equal(backStep({ mode: 'sw-over' }), 'cards');
});

test('in an app the button steps a page back first, the browser Back (which has done that) goes home', () => {
  assert.equal(backStep({ mode: 'sw-app', page: true }), 'page');
  assert.equal(backStep({ mode: 'sw-app', page: false }), 'home');
});

test('at the home screen there is nothing to do', () => {
  assert.equal(backStep({}), 'none');
  assert.equal(backStep(), 'none');
});
