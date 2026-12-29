// The filter bar's script (FilterBar.js): a search starts with Enter (the magnifier key of a phone) only, at every width; a change of a filter still sends at once. The module runs on a small made-up page (node has none).
import test from 'node:test';
import assert from 'node:assert/strict';

const on = {};
globalThis.document = { addEventListener: (name, run) => (on[name] ??= []).push(run), querySelectorAll: () => [], querySelector: () => null };
globalThis.addEventListener = () => {};
globalThis.Element = class {};
globalThis.MutationObserver = class { observe() {} };
globalThis.sessionStorage = { getItem: () => null, setItem() {}, removeItem() {} };
let narrow = false;
globalThis.matchMedia = () => ({ matches: narrow });
const fire = (name, event) => (on[name] ?? []).forEach((run) => run(event));

await import('./FilterBar.js');

const bar = () => {
  const form = { isConnected: true, sent: 0, requestSubmit() { this.sent++; } };
  const search = { matches: (s) => s === '.list-bar-search input', closest: () => form };
  return { form, search };
};

for (const [name, small] of [['wide', false], ['narrow', true]]) {
  test(`typing sends nothing, Enter sends once (${name})`, (t) => {
    t.mock.timers.enable({ apis: ['setTimeout'] });
    narrow = small;
    const { form, search } = bar();
    fire('input', { target: search });
    t.mock.timers.tick(60_000);
    fire('change', { target: search });      // leaving the field
    assert.equal(form.sent, 0);
    fire('keydown', { key: 'Enter', target: search, preventDefault() {} });
    assert.equal(form.sent, 1);
  });
}

test('a change of a filter still sends at once', () => {
  const { form } = bar();
  fire('change', { target: { matches: () => false, closest: (s) => (s === 'b-dropdown' ? null : form) } });
  assert.equal(form.sent, 1);
});
