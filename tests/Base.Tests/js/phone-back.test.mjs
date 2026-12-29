// The order of the phone's Back (decision 851), run by PhoneBackTests in node: PhoneBack.mjs is a copy of Components/DeskFrame/PhoneBack.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { backStep, pageStep, recentsOrder, frameName, PHONE_FRAME } from './PhoneBack.mjs';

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

test('the page step asks the page; an app without a way back goes home, one that never said keeps the history', () => {
  assert.equal(pageStep({ framed: true, can: true }), 'ask');
  assert.equal(pageStep({ framed: true, can: false }), 'home');
  assert.equal(pageStep({ framed: true }), 'history');
  assert.equal(pageStep({ framed: false, can: true }), 'home');
  assert.equal(pageStep(), 'home');
});

test('at the home screen there is nothing to do', () => {
  assert.equal(backStep({}), 'none');
  assert.equal(backStep(), 'none');
});

test('the open apps are the most recently used first, and an app that came to the front goes first', () => {
  const apps = [{ n: 'Mail', z: 5 }, { n: 'Todo', z: 7 }, { n: 'Files', z: 6 }];
  assert.deepEqual(recentsOrder(apps, (a) => a.z).map((a) => a.n), ['Todo', 'Files', 'Mail']);
  apps[0].z = 8;                                          // Mail is opened again: it comes to the front
  assert.deepEqual(recentsOrder(apps, (a) => a.z).map((a) => a.n), ['Mail', 'Todo', 'Files']);
  assert.deepEqual(apps.map((a) => a.n), ['Mail', 'Todo', 'Files'], 'the list given is not changed');
  assert.deepEqual(recentsOrder([], () => 0), []);
});

test('with an app open and nothing else, Back goes: page, then (the browser has used the pages) home, then nothing', () => {
  assert.equal(backStep({ mode: 'sw-app', page: true }), 'page');
  assert.equal(backStep({ mode: 'sw-app' }), 'home');
  assert.equal(backStep({ mode: '' }), 'none');
});

test('only the phone shell names its frames; a computer window is unnamed whatever its width', () => {
  assert.equal(frameName(true), PHONE_FRAME);
  assert.equal(PHONE_FRAME, 'b-phone-shell');
  assert.equal(frameName(false), '');
});
