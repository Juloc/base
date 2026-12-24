// The "sorted" event of <b-sortable>: once per move that changed the order, with the key of the row and of the one after it. The module runs on a small made-up page (node has none).
import test from 'node:test';
import assert from 'node:assert/strict';

const classes = () => { const set = new Set(); return { add: (c) => set.add(c), remove: (c) => set.delete(c), contains: (c) => set.has(c) }; };

class Row {
  constructor(list, key, numbered) {
    this.list = list; this.dataset = key ? { key } : {}; this.style = {}; this.classList = classes(); this.classList.add('sort-row');
    this.number = numbered ? { textContent: '' } : null;
    this.offsetHeight = 40;
    this.grip = { closest: (s) => (s === '.sort-grip' ? this.grip : s === '.sort-row' ? this : null), focus() {} };
  }
  get offsetTop() { return this.list.items.indexOf(this) * 40; }
  get previousElementSibling() { return this.list.items[this.list.items.indexOf(this) - 1] ?? null; }
  get nextElementSibling() { return this.list.items[this.list.items.indexOf(this) + 1] ?? null; }
  before(row) { this.list.insertBefore(row, this); }
  after(row) { this.list.insertBefore(row, this.nextElementSibling); }
  closest(s) { return s === '.sort-row' ? this : null; }
  querySelector(s) { return s === '.sort-n' ? this.number : null; }
  getBoundingClientRect() { return { top: this.offsetTop }; }
  animate() {}
}

class List {
  items = []; classList = classes();
  insertBefore(row, ref) {
    const at = this.items.indexOf(row);
    if (at >= 0) this.items.splice(at, 1);
    this.items.splice(ref ? this.items.indexOf(ref) : this.items.length, 0, row);
  }
  append(node) { this.insertBefore(node, null); }
}

let Sortable;
globalThis.HTMLElement = class extends EventTarget {
  dataset = {}; classList = classes();
  querySelectorAll() { return this.list.items.filter((r) => r instanceof Row); }
  querySelector(s) { return s === '.sortable' ? this.list : null; }
  setPointerCapture() {}
};
Object.assign(globalThis, {
  customElements: { define: (_, type) => { Sortable = type; } },
  matchMedia: () => ({ matches: true }), addEventListener: () => {}, scrollBy: () => {}, scrollY: 0, innerHeight: 800,
  requestAnimationFrame: () => 0, cancelAnimationFrame: () => {},
  document: { createElement: () => { const slot = { style: {}, setAttribute() {}, remove() { list.items.splice(list.items.indexOf(slot), 1); } }; return slot; } },
});
let list;
await import('./SortableList.js');

function make(numbered = true) {
  const el = new Sortable();
  list = el.list = new List();
  list.items = ['a', 'b', 'c'].map((k) => new Row(list, k, numbered));
  const said = [];
  el.addEventListener('sorted', (e) => said.push({ ...e.detail, bubbles: e.bubbles }));
  el.connectedCallback();
  return { el, said, order: () => list.items.map((r) => r.dataset.key).join('') };
}

// the events carry their target and fields themselves: a plain EventTarget has no tree
function send(el, type, fields) {
  const e = new Event(type, { cancelable: true });
  for (const [name, value] of Object.entries(fields)) Object.defineProperty(e, name, { value });
  el.dispatchEvent(e);
}
const key = (el, row, k) => send(el, 'keydown', { target: row.grip, key: k });
const press = (el, row) => send(el, 'pointerdown', { target: row.grip, button: 0, pointerType: 'mouse', pointerId: 1, clientY: row.offsetTop + 20 });
const pointer = (el, type, clientY) => send(el, type, { pointerId: 1, clientY });

test('an arrow key says which row stands before which, at the first and the last place too', () => {
  const { el, said, order } = make();
  const [a] = list.items;
  key(el, a, 'ArrowDown');
  assert.equal(order(), 'bac');
  key(el, a, 'ArrowDown');
  assert.equal(order(), 'bca');
  key(el, a, 'ArrowUp');
  key(el, a, 'ArrowUp');
  assert.deepEqual(said.map((s) => [s.key, s.before]), [['a', 'c'], ['a', null], ['a', 'c'], ['a', 'b']]);
  assert.ok(said.every((s) => s.bubbles));
});

test('an arrow key at an end moves nothing and says nothing', () => {
  const { el, said, order } = make();
  key(el, list.items[0], 'ArrowUp');
  key(el, list.items[2], 'ArrowDown');
  assert.equal(order(), 'abc');
  assert.deepEqual(said, []);
});

test('a button moves a row and says it once', () => {
  const { el, said } = make();
  const row = list.items[2];
  const button = { value: 'c:up', disabled: false, closest: (s) => (s === '.sort-row' ? row : button) };
  row.querySelector = () => null;
  send(el, 'click', { target: button });
  assert.deepEqual(said.map((s) => [s.key, s.before]), [['c', 'b']]);
});

test('a drag says one event when the row is let go at a new place', () => {
  const { el, said, order } = make();
  press(el, list.items[0]);
  pointer(el, 'pointermove', 60);
  pointer(el, 'pointermove', 140);
  pointer(el, 'pointerup', 140);
  pointer(el, 'lostpointercapture', 140);
  assert.equal(order(), 'bca');
  assert.deepEqual(said.map((s) => [s.key, s.before]), [['a', null]]);
});

test('pressed and let go in place, or cancelled, says nothing', () => {
  const { el, said, order } = make();
  press(el, list.items[1]);
  pointer(el, 'pointerup', 60);
  press(el, list.items[1]);
  pointer(el, 'pointermove', 140);
  pointer(el, 'pointercancel', 140);
  assert.equal(order(), 'abc');
  assert.deepEqual(said, []);
});

test('rows without a number move without an error', () => {
  const { el, said, order } = make(false);
  key(el, list.items[1], 'ArrowUp');
  press(el, list.items[2]);
  pointer(el, 'pointermove', 0);
  pointer(el, 'pointerup', 0);
  assert.equal(order(), 'cba');
  assert.deepEqual(said.map((s) => [s.key, s.before]), [['b', 'a'], ['c', 'b']]);
});
