// Back means back (decision 1061): which entry of the tab's history is "the place before". Run by BackTests in node: Return.mjs is a copy of Components/Return/Return.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { walk, lines, placesFor, leadsBack, besideAlready, cameTo } from './Return.mjs';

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

/** what a form at `action` on the page `here` says; `auto`: the page sends by itself; `door`: a page without the frame (the sign-in) */
function says({ here, action, auto = false, door = false }) {
  const names = ['document', 'location', 'navigation'], before = names.map((name) => Object.getOwnPropertyDescriptor(globalThis, name));
  const at = new URL(here, 'https://app.example.com');
  const entry = (u, index) => ({ key: 'k' + index, index, url: null, getState: () => ({ baseBack: { u } }) });
  const entries = [entry('/start', 0), entry(here, 1)];
  const all = {
    document: { querySelector: (what) => (what === 'b-autostart' ? auto : what === '.shell-main' ? !door : false) ? {} : null },
    location: { href: at.href, origin: at.origin, pathname: at.pathname, search: at.search },
    navigation: { entries: () => entries, currentEntry: entries[1] },
  };
  names.forEach((name) => Object.defineProperty(globalThis, name, { value: all[name], configurable: true, writable: true }));
  try {
    const form = { getAttribute: (name) => ({ method: 'post', action })[name] ?? null, hasAttribute: () => false, querySelector: () => null, closest: () => null };
    return placesFor(form, null);
  } finally {
    names.forEach((name, i) => { if (before[i]) Object.defineProperty(globalThis, name, before[i]); else delete globalThis[name]; });
  }
}

test('a page that sends by itself never names itself, or it would send without end; a door says nothing', () => {
  const landing = { here: '/settings/google?outside=google&result=ready', action: '/settings/google/finish' };
  assert.equal(says({ ...landing, auto: true }).text, '/start');
  assert.equal(says(landing).text, '/settings/google?outside=google&result=ready\n/start');       // the same button on a page that waits for a press
  assert.equal(says({ here: '/sign-in', action: '/api/auth/hub/begin', auto: true, door: true }), null);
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

test('in a window of the own desk a written way to the desk itself is nowhere to go; another app keeps its written "/" (decision 1065)', () => {
  const here = 'https://app.example.com/settings';
  assert.equal(leadsBack('/', here, '/'), false);
  assert.equal(leadsBack('/?x=1', here, '/'), false);
  assert.equal(leadsBack('/desk/', here, '/desk'), false);
  assert.equal(leadsBack('/items', here, '/'), true);
  assert.equal(leadsBack('/', here, '/desk'), true);
  assert.equal(leadsBack('/', here, null), true, 'no desk of the own around it');
  assert.equal(leadsBack('', here, null), false);
  assert.equal(leadsBack(null, here, '/'), false);
});

test('a page with a way of its own: the address the person came to first is the oldest of the same path after the place before (decision 1068)', () => {
  const first = (list, from) => cameTo(at(list), list.length - 1, from);
  const inside = ['/settings', '/files?path=/a', '/files?path=/a/b', '/files?path=/a/b/c'];
  assert.equal(first(inside, 0), '/files?path=/a');
  assert.equal(first(inside.slice(1), -1), '/files?path=/a', 'opened directly');
  assert.equal(first(['/files?path=/x', '/settings', '/files?path=/a/b'], 1), '/files?path=/a/b', 'an earlier visit does not count');
  assert.equal(first(['/files?path=/a', { at: null }, '/files?path=/a/b'], -1), '/files?path=/a', 'an entry nobody knows');
  assert.equal(first(['/files'], -1), '/files');
});

test('the list of the settings that stands beside the page is nowhere to go; an area of it is, and so is the list when it is not shown', () => {
  const here = 'https://app.example.com/settings/account', list = ['/settings/account', '/settings/connections'];
  assert.equal(besideAlready('/settings', here, list), true);
  assert.equal(besideAlready('/settings/', here, list), true);
  assert.equal(besideAlready('/settings/connections', here, list), false, 'the area above this page');
  assert.equal(besideAlready('/items', here, list), false);
  assert.equal(besideAlready('/settings', here, []), false, 'a phone: the list is a page of its own');
  assert.equal(besideAlready('', here, list), false);
});
