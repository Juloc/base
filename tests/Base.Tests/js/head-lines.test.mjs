// HeadLines.js against a tiny fake DOM (no library): the lines are built with textContent, a label with markup stays text, a line without href fires base-head-line and closes the menu.
import test from 'node:test';
import assert from 'node:assert/strict';

class El {
  constructor(tag) { this.tag = tag; this.kids = []; this.attrs = {}; this.on = {}; this.dataset = {}; this.hidden = false; this.text = ''; this.previousElementSibling = null; this.className = ''; this.popover = null; }
  setAttribute(k, v) { this.attrs[k] = v; }
  set textContent(v) { this.text = v; }
  get textContent() { return this.text; }
  set innerHTML(v) { throw new Error('innerHTML is never used'); }
  append(...c) { this.kids.push(...c); }
  replaceChildren(...c) { this.kids = [...c]; }
  addEventListener(n, f) { this.on[n] = f; }
  click() { this.on.click(); }
  closest() { return popover; }
}

const events = [];
const popover = { closed: 0, hidePopover() { this.closed++; } };

globalThis.location = { href: 'https://example.com/files', origin: 'https://example.com' };
globalThis.window = globalThis;
let host = null;
globalThis.HTMLElement = El;
globalThis.customElements = { define(name, type) { assert.equal(name, 'b-headlines'); host = new type(name); } };
globalThis.document = {
  createElement: (t) => new El(t),
  createElementNS: (_n, t) => new El(t),
  querySelector: (s) => (s === 'b-headlines' ? host : null),
  dispatchEvent: (e) => { events.push(e); return true; },
};
await import('./HeadLines.js');
host.dataset.icons = '/a/0123456789abcdef/icons.svg';
host.hidden = true;
host.previousElementSibling = new El('a');

const find = (el, tag) => el.kids.filter((k) => k.tag === tag);

test('lines are built with textContent only, a separator comes first and a checked line is marked', () => {
  window.baseHeadMenu.set([{ icon: 'list', label: 'Sort <b>by</b> name', checked: true }, '-', { icon: 'trash', label: 'Delete', danger: true }]);
  assert.equal(host.hidden, false);
  assert.equal(host.kids[0].attrs.role, 'separator');                    // the server wrote lines before this group
  const first = host.kids[1];
  assert.equal(first.tag, 'button');
  assert.equal(first.attrs['aria-checked'], 'true');
  const label = first.kids.find((k) => k.className === 'grow');
  assert.equal(label.text, 'Sort <b>by</b> name');                      // text, not markup
  assert.equal(label.kids.length, 0);
  assert.equal(host.kids[2].attrs.role, 'separator');
  assert.match(host.kids[3].className, /danger/);
  const use = first.kids[0].kids[0];
  assert.equal(use.attrs.href, '/a/0123456789abcdef/icons.svg#list');
});

test('a line without href fires base-head-line with its index and closes the menu; a bad href is no link', () => {
  events.length = 0;
  window.baseHeadMenu.set([{ icon: 'list', label: 'A' }, '-', { label: 'B' }, { label: 'C', href: 'javascript:alert(1)' }, { label: 'D', href: '/other' }, { label: 'E', href: 'https://other.example.com/' }]);
  const items = host.kids.slice(1);
  items[2].click();                                                      // "B" is the third entry of the array
  assert.equal(events.length, 1);
  assert.equal(events[0].type, 'base-head-line');
  assert.equal(events[0].detail.index, 2);
  assert.equal(popover.closed, 1);
  assert.equal(items[3].tag, 'button');                                  // javascript: is no link
  assert.equal(items[4].tag, 'a');
  assert.equal(items[4].attrs.href, '/other');
  assert.equal(items[5].tag, 'button');                                  // another origin is no link
});

test('set([]) hides the group and empties it', () => {
  window.baseHeadMenu.set([{ label: 'A' }]);
  window.baseHeadMenu.set([]);
  assert.equal(host.hidden, true);
  assert.equal(host.kids.length, 0);
});
