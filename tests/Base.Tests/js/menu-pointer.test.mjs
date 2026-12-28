// A list opened at the pointer (openMenuAt: a right click, a row's "⋯") gives that place back when it closes: the next opening by its key stands at the key, never at 0,0. A tiny fake of the browser with its queued toggle event.
import { test } from 'node:test';
import assert from 'node:assert/strict';

class El {
  listeners = {};
  once = new Set();
  addEventListener(type, f, options) { (this.listeners[type] ??= new Set()).add(f); if (options?.once) this.once.add(f); }
  removeEventListener(type, f) { this.listeners[type]?.delete(f); }
  fire(type) {
    for (const f of [...this.listeners[type] ?? []]) {
      if (this.once.delete(f)) this.listeners[type].delete(f);
      f({ currentTarget: this, target: this });
    }
  }
}
let queued = [];
const toggles = () => { while (queued.length) queued.shift()(); };      // one event for all changes since the last, as the browser does

class Details extends El {
  #open = false;
  #pending = false;
  constructor() {
    super();
    const classes = new Set();
    let popover = false;
    this.panel = {
      style: {}, offsetWidth: 200, offsetHeight: 100,
      classList: { add: (c) => classes.add(c), remove: (c) => classes.delete(c), contains: (c) => classes.has(c) },
      setAttribute() {}, removeAttribute() {}, contains: () => false, querySelector: () => null,
      showPopover: () => { popover = true; }, hidePopover: () => { popover = false; }, matches: () => popover,
      getBoundingClientRect: () => ({ left: 0, top: 0 }),
    };
    this.summary = new El();
    this.summary.parentElement = this;
    this.summary.getBoundingClientRect = () => ({ left: 500, top: 300, right: 532, bottom: 332, width: 32, height: 32 });
  }
  get open() { return this.#open; }
  set open(value) {
    if (value === this.#open) return;
    this.#open = value;
    if (this.#pending) return;
    this.#pending = true;
    queued.push(() => { this.#pending = false; this.fire('toggle'); });
  }
  press() { this.summary.fire('click'); this.open = !this.open; }
  closest(s) { return s.includes('.c-act') ? this : null; }      // the "⋯" of a row
  matches() { return false; }
  get classList() { return { contains: (c) => c === 'menu-wrap' || false }; }
  querySelector(s) { return s.includes('summary') ? this.summary : this.panel; }
}
globalThis.HTMLDetailsElement = Details;
globalThis.Node = El;
globalThis.document = { documentElement: { clientWidth: 1440, clientHeight: 900 }, querySelector: () => null, querySelectorAll: () => [] };
globalThis.innerWidth = 1440;
globalThis.innerHeight = 900;
globalThis.matchMedia = () => ({ matches: false });
globalThis.addEventListener = () => {};
globalThis.removeEventListener = () => {};
const { openMenuAt, topLayer } = await import('./menu-at.mjs');

// what Menu.js does for every toggle
const menu = () => { const d = new Details(); d.addEventListener('toggle', () => { if (d.open) topLayer(d); }); return d; };
const where = (d) => [d.panel.style.left, d.panel.style.top, d.panel.classList.contains('at-pointer')];
const atKey = ['332px', '338px', false];       // under the key, right edges together
const atPointer = ['700px', '420px', true];

function byKey(d) { d.press(); toggles(); assert.deepEqual(where(d), atKey); d.press(); toggles(); }
function byPointer(d) { openMenuAt(d, 700, 420); toggles(); assert.deepEqual(where(d), atPointer); d.open = false; toggles(); assert.equal(d.panel.classList.contains('at-pointer'), false); }

test('three times by its key', () => { const d = menu(); byKey(d); byKey(d); byKey(d); });
test('three times at the pointer', () => { const d = menu(); byPointer(d); byPointer(d); byPointer(d); });
test('mixed', () => { const d = menu(); byPointer(d); byKey(d); byPointer(d); byKey(d); byKey(d); byPointer(d); byKey(d); });

test('closed and pressed again before the browser says so', () => {
  const d = menu();
  openMenuAt(d, 700, 420); toggles();
  d.open = false; d.press(); toggles();
  assert.deepEqual(where(d), atKey);
});

test('a right click on an open list moves it, and closing still gives the place back', () => {
  const d = menu();
  openMenuAt(d, 100, 100); toggles();
  d.open = false; openMenuAt(d, 700, 420); toggles();
  assert.deepEqual(where(d), atPointer);
  d.open = false; toggles();
  byKey(d);
});
