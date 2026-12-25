// What closes an open menu (Menu.js): Escape takes the menu only (the dialog round it stays for the next one), and a press on the ground behind a sheet closes it and goes no further.
import { test } from 'node:test';
import assert from 'node:assert/strict';

let BMenu;
globalThis.HTMLElement = class { on = {}; addEventListener(type, f) { this.on[type] = f; } removeEventListener() {} };
globalThis.customElements = { define: (_, c) => { BMenu = c; } };
globalThis.document = { addEventListener(type, f) { this.down = f; }, removeEventListener() {} };
await import('./Menu.js');

function menu() {
  const panel = {};
  const scrim = { className: 'menu-scrim' };
  const summary = { focused: false, focus() { this.focused = true; } };
  const d = { open: true, contains: (t) => t === panel || t === scrim, querySelector: (s) => (s === 'summary' ? summary : panel) };
  const el = new BMenu();
  el.querySelectorAll = () => (d.open ? [d] : []);
  scrim.parentElement = d;
  el.connectedCallback();
  return { el, d, panel, scrim, summary };
}
const event = (more) => ({ stopped: false, prevented: false, preventDefault() { this.prevented = true; }, stopPropagation() { this.stopped = true; }, ...more });

test('the first Escape closes the menu and is used up, the next one passes', () => {
  const { el, d, summary } = menu();
  const first = event({ key: 'Escape' });
  el.on.keydown(first);
  assert.deepEqual([d.open, first.prevented, first.stopped, summary.focused], [false, true, true, true]);
  const second = event({ key: 'Escape' });
  el.on.keydown(second);
  assert.deepEqual([second.prevented, second.stopped], [false, false]);
});

test('a press beside the sheet closes on the click, which reaches nothing else', () => {
  const { el, d, scrim } = menu();
  const down = event({ target: scrim });
  globalThis.document.down(down);
  assert.deepEqual([d.open, down.prevented], [true, true]);
  const click = event({ target: scrim });
  el.on.click(click);
  assert.deepEqual([d.open, click.prevented, click.stopped], [false, true, true]);
});

test('a press on the sheet itself leaves it open', () => {
  const { el, d, panel } = menu();
  el.on.click(event({ target: panel }));
  assert.equal(d.open, true);
});
