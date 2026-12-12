// The filter of the desk's dock messages (decision 475), run by DeskDockTests in node: DockFilter.mjs is a copy of Components/DeskFrame/DockFilter.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { acceptDock, cleanIcon, cutTitle, MAX_ITEMS, MAX_TITLE, MAX_ICON } from './DockFilter.mjs';

const APP = 'https://remote.example';
const frame = {};                       // stands for the contentWindow of the app's iframe
const item = (over = {}) => ({ id: 'w1', title: 'Terminal', active: true, ...over });
const msg = (items, over = {}) => ({ data: { t: 'base.dock', items }, origin: APP, source: frame, ...over });
const ok = (event, opted = true, origin = APP, win = frame) => acceptDock(event, win, origin, opted);
const PNG = 'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/q842iQAAAABJRU5ErkJggg==';

test('a good message gives the clean items', () => {
  assert.deepEqual(ok(msg([item(), item({ id: 'w2', title: 'Editor', active: false, count: 3 })])), [
    { id: 'w1', title: 'Terminal', active: true }, { id: 'w2', title: 'Editor', active: false, count: 3 }]);
  assert.deepEqual(ok(msg([])), []);                                  // an empty list is valid: it removes the pills
});

test('a message from another origin is dropped', () => {
  for (const origin of ['https://evil.example', 'http://remote.example', 'https://remote.example:8443', 'https://remote.example.evil.example', 'null', '', undefined])
    assert.equal(ok(msg([item()], { origin })), null, String(origin));
});

test('a message from another window is dropped, also with the right origin', () => {
  assert.equal(ok(msg([item()], { source: {} })), null);
  assert.equal(ok(msg([item()], { source: null })), null);
  assert.equal(ok(msg([item()], { source: undefined }), true, APP, undefined), null);        // no frame window at all
  assert.equal(ok(msg([item()], { source: undefined }), true, APP, null), null);
});

test('an app that did not opt in is dropped', () => {
  assert.equal(ok(msg([item()]), false), null);
});

test('no app origin, or the opaque one, never matches', () => {
  assert.equal(ok(msg([item()], { origin: 'null' }), true, 'null'), null);
  assert.equal(ok(msg([item()], { origin: '' }), true, ''), null);
});

test('the shape of the message is fixed', () => {
  assert.equal(ok({ data: { t: 'other', items: [item()] }, origin: APP, source: frame }), null);
  assert.equal(ok({ data: { items: [item()] }, origin: APP, source: frame }), null);
  assert.equal(ok({ data: { t: 'base.dock' }, origin: APP, source: frame }), null);
  assert.equal(ok({ data: { t: 'base.dock', items: 'x' }, origin: APP, source: frame }), null);
  assert.equal(ok({ data: { t: 'base.dock', items: { length: 1, 0: item() } }, origin: APP, source: frame }), null);
  assert.equal(ok({ data: 'base.dock', origin: APP, source: frame }), null);
  assert.equal(ok({ data: null, origin: APP, source: frame }), null);
  assert.equal(ok({ data: [item()], origin: APP, source: frame }), null);
});

test('at most 50 items', () => {
  const many = (n) => Array.from({ length: n }, (_, i) => item({ id: 'w' + i }));
  assert.equal(ok(msg(many(MAX_ITEMS)))?.length, MAX_ITEMS);
  assert.equal(ok(msg(many(MAX_ITEMS + 1))), null);
});

test('a bad id drops the message', () => {
  for (const id of ['', ' ', 'a b', 'a/b', '<b>', 'a"b', 'é', 'x'.repeat(65), 5, null, undefined, {}, ['a'], 'a\n'])
    assert.equal(ok(msg([item({ id })])), null, JSON.stringify(id));
  for (const id of ['a', 'A_b-c.d:e', 'x'.repeat(64), '0'])
    assert.ok(ok(msg([item({ id })])), id);
  assert.equal(ok(msg([item(), item()])), null);                       // the same id twice
});

test('a bad title, active or count drops the message', () => {
  for (const title of [5, null, undefined, {}, ['a']]) assert.equal(ok(msg([item({ title })])), null);
  for (const active of ['true', 1, 0, null, undefined]) assert.equal(ok(msg([item({ active })])), null);
  for (const count of [-1, 100, 1.5, '3', null, NaN, Infinity, {}]) assert.equal(ok(msg([item({ count })])), null, String(count));
  for (const count of [0, 1, 99]) assert.equal(ok(msg([item({ count })]))[0].count, count);
});

test('an item that is not a plain object drops the message', () => {
  for (const bad of [null, 5, 'x', [], [item()], new Date(), new (class X { constructor() { Object.assign(this, item()); } })()])
    assert.equal(ok(msg([bad])), null);
  assert.ok(ok(msg([Object.assign(Object.create(null), item())])));
});

test('a long title is cut to 80 characters, never inside a character', () => {
  const t = ok(msg([item({ title: 'x'.repeat(500) })]))[0].title;
  assert.equal(t.length, MAX_TITLE);
  const emoji = ok(msg([item({ title: '\u{1F600}'.repeat(100) })]))[0].title;
  assert.equal(Array.from(emoji).length, MAX_TITLE);
  assert.ok(!/[\ud800-\udbff]$/.test(emoji));
});

test('markup in a title stays text, unchanged (the desk sets textContent)', () => {
  const title = '<img src=x onerror=alert(1)><script>alert(2)</script>&amp;';
  assert.equal(ok(msg([item({ title })]))[0].title, title);
});

test('unknown keys are not passed on', () => {
  const [one] = ok(msg([item({ href: 'javascript:alert(1)', html: '<b>', onclick: 'x', __proto__: { evil: 1 } })]));
  assert.deepEqual(Object.keys(one).sort(), ['active', 'id', 'title']);
});

test('the icon is a small PNG data address; any other icon is dropped, the item stays', () => {
  assert.equal(ok(msg([item({ icon: PNG })]))[0].icon, PNG);
  const without = (icon) => { const r = ok(msg([item({ icon })])); assert.equal(r.length, 1); assert.equal('icon' in r[0], false, String(icon).slice(0, 40)); };
  without('data:image/svg+xml;base64,PHN2Zz48L3N2Zz4=');                           // svg
  without('data:image/jpeg;base64,/9j/4AAQSkZJRgABAQ==');                          // another type
  without('data:image/PNG;base64,' + PNG.slice(22));                               // the prefix must match exactly
  without('data:image/png;charset=utf-8;base64,' + PNG.slice(22));
  without('DATA:image/png;base64,' + PNG.slice(22));
  without(' ' + PNG);
  without('data:image/png,' + PNG.slice(22));                                      // not base64
  without('https://evil.example/a.png');
  without('javascript:alert(1)');
  without('data:image/png;base64,');                                               // empty
  without('data:image/png;base64,' + PNG.slice(22, -1));                           // not a multiple of 4
  without('data:image/png;base64,iVBORw0KGgo=AAAA');                                // padding in the middle
  without('data:image/png;base64,iVBORw0KGgo*AAA');                                // not base64 characters
  without('data:image/png;base64,iVBOR w0KGgoAAAA');                               // a space
  without('data:image/png;base64,iVBORw0KGgoAAAA\n');                              // a line break
  without('data:image/png;base64,iVBORw0KGgoAA===');                               // too much padding
  without('data:image/png;base64,' + 'A'.repeat(100));                             // not a PNG signature
  without('data:image/png;base64,iVBORw0KGgo' + 'A'.repeat(16360 - 11 + 4));         // one block over the limit
  without(5); without(null); without({}); without(['x']);
  assert.notEqual(cleanIcon('data:image/png;base64,iVBORw0KGgo' + 'A'.repeat(16360 - 11)), null);     // the limit itself is allowed
});

test('a huge title is cut by its length before it is walked, and still gives MAX_TITLE characters', () => {
  const big = 'a'.repeat(5_000_000);
  const t0 = Date.now();
  const r = ok(msg([item({ title: big })]));
  assert.equal(r[0].title.length, MAX_TITLE);
  assert.ok(Date.now() - t0 < 500);
  assert.equal(ok(msg([item({ title: '😀'.repeat(1000) })]))[0].title, '😀'.repeat(MAX_TITLE));      // not in the middle of a character
  assert.equal(cutTitle('x'.repeat(4 * MAX_TITLE + 1)).length, MAX_TITLE);
});
