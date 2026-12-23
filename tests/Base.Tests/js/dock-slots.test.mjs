// The least widths of the places of the phone's bar, run by DockTests in node: Dock.mjs is a copy of Components/Dock/Dock.js beside a stand-in for dom.js.
import test from 'node:test';
import assert from 'node:assert/strict';

globalThis.window = globalThis;
globalThis.parent = globalThis;
const { slotWidths } = await import('./Dock.mjs');

const names = [62, 46, 38, 60, 72];     // five places with a long last name
const sum = (w) => w.reduce((a, b) => a + b, 0);

test('five places fit the row of a 375 px phone with every name whole', () => {
  const widths = slotWidths(names, 337);
  assert.ok(sum(widths) <= 337, `the row swipes: ${sum(widths)}`);
  widths.forEach((w, i) => assert.ok(w > names[i], `name ${i} is cut`));
});

test('with room every name keeps its 28 px', () => assert.deepEqual(slotWidths(names, 426), names.map((n) => n + 28)));

test('more than five places keep their 28 px and swipe', () => assert.deepEqual(slotWidths([...names, 50], 337), [...names, 50].map((n) => n + 28)));

test('a hidden row (no width) keeps the 28 px', () => assert.deepEqual(slotWidths(names, 0), names.map((n) => n + 28)));
