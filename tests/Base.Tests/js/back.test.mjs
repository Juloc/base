// Back means back (decision 1061): which entry of the tab's history is "the place before". Run by BackTests in node: Return.mjs is a copy of Components/Return/Return.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { walk, lines } from './Return.mjs';

const at = (list) => list.map((one) => typeof one === 'string' ? { at: one } : one);
const before = (list) => walk(at(list), list.length - 1).map((e) => e.at);

test('list, details, edit, save, back', () => {
  const history = ['/items?f=open', '/items/5', { at: '/items/5/edit', posted: true }, '/items/5'];
  assert.deepEqual(before(history), ['/items?f=open']);
  assert.deepEqual(before(history.slice(0, 3)), ['/items/5', '/items?f=open'], 'from the edit page');
});

test('details over details goes one at a time', () => {
  assert.deepEqual(before(['/items', '/items/5', '/items/6']), ['/items/5', '/items']);
});

test('the same path with another filter is no other place, and each path is given once', () => {
  assert.deepEqual(before(['/start', '/items?f=a', '/items?f=b']), ['/start']);
  assert.deepEqual(before(['/items?f=a', '/items/5', '/items?f=b', '/items/6']), ['/items?f=b', '/items/5']);
});

test('a sent form and a page that sends by itself are skipped', () => {
  assert.deepEqual(before(['/items', { at: '/connect', auto: true }, { at: '/items/new', posted: true }, '/items/9']), ['/items']);
});

test('none: a bookmark, a new tab, only this page, an entry nobody knows', () => {
  assert.deepEqual(before(['/items/5']), []);
  assert.deepEqual(before(['/items/5?a', '/items/5?b']), []);
  assert.deepEqual(before([{ at: null }, '/items/5']), []);
  assert.deepEqual(walk([], -1), []);
});

test('at most five, newest first', () => {
  assert.deepEqual(before(['/a', '/b', '/c', '/d', '/e', '/f', '/g']), ['/f', '/e', '/d', '/c', '/b']);
});

test('a button of a page starts with the page itself; the field is bounded', () => {
  const found = at(['/items', '/start']);
  assert.equal(lines('/items/5?tab=2', found, false), '/items/5?tab=2\n/items\n/start');
  assert.equal(lines('/items/5/edit', found, true), '/items\n/start');
  assert.equal(lines('/items/5/edit', [], true), '');
  assert.equal(lines('/x', at(['/' + 'y'.repeat(3400), '/' + 'z'.repeat(3400)]), true).split('\n').length, 1);
});

const first = readFileSync(new URL('./Arrow.first.js', import.meta.url), 'utf8');
/** runs the script of the head against a made-up page and says the classes it put on <html> */
function paint({ states = [], framed = false, meta = false, stored = null, path = '/items/5' }) {
  const classes = [];
  const window = { navigation: { currentEntry: { index: states.length }, entries: () => [...states, undefined].map((s) => ({ getState: () => s && { baseBack: s } })) } };
  window.parent = framed ? {} : window;
  new Function('window', 'document', 'sessionStorage', 'location', first)(window, { documentElement: { classList: { add: (c) => classes.push(c) } }, querySelector: () => (meta ? {} : null) }, { getItem: () => stored }, { pathname: path });
  return classes;
}

test('before the first paint the arrow is usable only when walk() would find a place', () => {
  assert.deepEqual(paint({ states: [{ u: '/items?f=a' }] }), ['can-back']);
  assert.deepEqual(paint({ states: [] }), []);
  assert.deepEqual(paint({ states: [{ u: '/items/5?x' }, { u: '/items/new', posted: true }, { u: '/connect', auto: true }, undefined] }), []);
});

test('the desk that draws the arrow is remembered, only for a framed page that names one', () => {
  assert.deepEqual(paint({ framed: true, meta: true, stored: '1' }), ['desk-back']);
  assert.deepEqual(paint({ framed: false, meta: true, stored: '1' }), []);
  assert.deepEqual(paint({ framed: true, meta: false, stored: '1' }), []);
});
