// OpenInDesk.js against a tiny fake DOM, run by DeskWindowsTests in node: a chosen line closes its menu, a popover and a <details> alike.
import test from 'node:test';
import assert from 'node:assert/strict';

let click = null;
globalThis.location = { origin: 'https://example.com' };
globalThis.window = { parent: { location: { origin: 'https://example.com' }, postMessage() {} }, open() {} };
globalThis.document = { addEventListener(name, run) { if (name === 'click') click = run; } };
globalThis.Element = class {};
await import('./OpenInDesk.js');

const press = (found) => {
  const link = new Element();
  link.href = 'https://notes.example.com/';
  link.dataset = {};
  link.closest = (selector) => (selector.startsWith('a[') ? link : found[selector] ?? null);
  click({ button: 0, target: link, preventDefault() {} });
};

test('an open popover is hidden', () => {
  const popover = { closed: 0, matches: () => true, hidePopover() { this.closed++; } };
  press({ '[popover]': popover });
  assert.equal(popover.closed, 1);
});

test('the list of a b-menu closes by its details, a row list in the top layer too', () => {
  const details = { open: true };
  const panel = { matches: () => true, hidePopover() { assert.fail('the details closes it (menu-at.js)'); } };
  press({ 'b-menu > details[open]': details, '[popover]': panel });
  assert.equal(details.open, false);
});
