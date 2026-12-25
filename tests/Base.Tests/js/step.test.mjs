// Back closes the topmost window over the page first (decision 1067). Run by StepTests in node against a made-up history: Step.mjs, LeaveGuard.mjs, Return.mjs and dom.mjs are copies of the scripts.
import test from 'node:test';
import assert from 'node:assert/strict';
import { walk } from './Return.mjs';        // imported before there is a document: nothing of it starts

const set = (name, value) => Object.defineProperty(globalThis, name, { value, configurable: true, writable: true });
const tick = (ms = 15) => new Promise((resolve) => setTimeout(resolve, ms));
let count = 0;

/** A tab: entries of one document, the history, the Navigation API, and a page that knows its open list and question. A new Step.js for each. */
async function tab({ framed = false, frames = 0, entries = [null], index = entries.length - 1, from = null } = {}) {
  const listeners = {}, log = [], asked = [];
  const list = entries.map((state) => ({ state, url: '/list' }));
  let other = 0, at = index;
  const page = { dd: null };
  const fire = (name, event) => { for (const run of listeners[name] ?? []) run(event); };
  const history = {
    scrollRestoration: 'auto',
    get state() { return list[at].state; },
    get length() { return list.length + other; },
    pushState(state, _, url) { list.splice(at + 1, list.length, { state, url: url ?? list[at].url }); at++; log.push('push'); },
    replaceState(state, _, url) { list[at] = { state, url: url ?? list[at].url }; log.push('replace'); },
    go(delta) {
      log.push('go ' + delta);
      const to = at + delta;      // as in a browser: where it goes is fixed by the call
      setImmediate(() => {      // after the call, as in a browser
        if (to < 0 || to >= list.length) return;
        const was = at;
        at = to;
        fire('currententrychange', { from: { index: was } });
        fire('popstate', {});
      });
    },
  };
  const window = {};
  window.parent = framed ? {} : window;
  window.length = frames;
  set('window', window);
  set('history', history);
  set('location', { get href() { return list[at].url; } });
  set('navigation', { get currentEntry() { return { index: at }; }, get canGoForward() { return at < list.length - 1; }, activation: { from: from === null ? null : { index: from } }, addEventListener: (name, run) => (listeners[name] ??= []).push(run) });
  set('addEventListener', (name, run) => (listeners[name] ??= []).push(run));
  set('document', {
    readyState: 'complete', addEventListener() {}, activeElement: null,
    querySelector: (what) => what === '.dd-list, .zpop' ? page.dd : what === 'dialog.asking-discard' ? asked.find((q) => q.open) ?? null : null,
    querySelectorAll: () => [],
    importNode: () => ({ firstElementChild: question(asked) }),
    body: { append() {}, dispatchEvent: (e) => page.press?.(e) },
  });
  set('PointerEvent', class { constructor(type, init) { Object.assign(this, { type }, init); } });
  set('FormData', class { *[Symbol.iterator]() {} });
  const step = await import('./Step.mjs?' + ++count);
  await tick();
  return {
    step, history, log, page, asked,
    get index() { return at; },
    get entry() { return list[at]; },
    /** the person presses Back (or Forward) */
    async press(delta = -1) { history.go(delta); log.pop(); await tick(); },
    /** another app of the frame adds an entry of its own */
    elsewhere() { other++; },
    fragment() { list.splice(at + 1, list.length, { state: null, url: '/list#x' }); at++; fire('popstate', {}); },
    pushes: () => log.filter((l) => l === 'push').length,
    goes: () => log.filter((l) => l.startsWith('go ')),
  };
}

// the base's question, as LeaveGuard.js copies it out of the form
function question(asked) {
  const on = {};
  const q = {
    open: false, classList: { add() {} }, addEventListener: (name, run) => { on[name] = run; }, showModal() { q.open = true; }, close() { q.open = false; on.close?.(); }, remove() {}, querySelector: () => null,
    press(which) { on.click({ target: { closest: (what) => what === '[data-discard-' + which + ']' ? {} : null } }); },
  };
  asked.push(q);
  return q;
}

/** A window over the page; `unsaved`: it holds a form the server showed again. */
function win(order, name, { unsaved = false } = {}) {
  const form = { dataset: { guard: 'changed' }, querySelector: () => ({ content: {} }) };
  const el = { isConnected: true, contains: () => false, querySelector: () => null, querySelectorAll: (what) => (unsaved && what === 'form[data-guard]' ? [form] : []) };
  return { el, close: () => order.push(name) };
}

test('Back with one window closes it and nothing else moves', async () => {
  const t = await tab(), order = [];
  const one = t.step.opened(win(order, 'one'));
  assert.equal(t.history.state.baseStep, 1);
  await t.press();
  assert.deepEqual([order, t.index, t.pushes(), t.goes(), one.open], [['one'], 0, 1, [], false]);
  await one.done();      // the close event says it again
  assert.deepEqual(t.goes(), []);
});

test('two windows close one after the other', async () => {
  const t = await tab(), order = [];
  t.step.opened(win(order, 'one'));
  t.step.opened(win(order, 'two'));
  await t.press();
  assert.deepEqual([order, t.index], [['two'], 1]);
  await t.press();
  assert.deepEqual([order, t.index], [['two', 'one'], 0]);
});

test('a jump over both closes both, the top one first', async () => {
  const t = await tab(), order = [];
  t.step.opened(win(order, 'one'));
  t.step.opened(win(order, 'two'));
  await t.press(-2);
  assert.deepEqual([order, t.index, t.goes()], [['two', 'one'], 0, []]);
});

test('something small open on top closes alone, the window stays', async () => {
  const t = await tab(), order = [], presses = [];
  t.step.opened(win(order, 'one'));
  t.page.dd = {};
  t.page.press = (e) => { presses.push([e.type, e.button]); t.page.dd = null; };
  await t.press();
  assert.deepEqual([presses, order, t.index, t.goes()], [[['pointerdown', -1]], [], 1, ['go 1']]);
  await t.press();
  assert.deepEqual([order, t.index], [['one'], 0]);
});

test('an unsaved form asks and never pushes: keep changes nothing, drop goes', async () => {
  const t = await tab(), order = [];
  t.step.opened(win(order, 'one', { unsaved: true }));
  await t.press();
  assert.deepEqual([t.asked.length, order, t.index, t.pushes()], [1, [], 1, 1]);
  t.asked[0].press('keep');
  await tick();
  assert.deepEqual([order, t.index], [[], 1]);
  await t.press();
  t.asked[1].press('drop');
  await tick();
  assert.deepEqual([order, t.index, t.pushes()], [['one'], 0, 1]);
});

test('a fragment navigation is not Back', async () => {
  const t = await tab(), order = [];
  t.step.opened(win(order, 'one'));
  t.fragment();
  await tick();
  assert.deepEqual([order, t.goes()], [[], []]);
  assert.equal(t.step.popped({ depth: 0, count: 1, index: 2, top: 1 }), 'stay');
  assert.equal(t.step.popped({ depth: 0, count: 1, index: 0, top: 1 }), 'back');
  assert.equal(t.step.popped({ depth: 0, count: 1 }), 'back', 'without the Navigation API the depth says it');
});

test('X in a frame leaves the entry when another app moved the history', async () => {
  for (const [entries, moved] of [[[null], true], [Array(49).fill(null), false]]) {      // another app added one; 50 entries, where the length no longer says anything
    const t = await tab({ framed: true, entries }), order = [];
    const one = t.step.opened(win(order, 'one'));
    if (moved) t.elsewhere();
    await one.done();
    assert.deepEqual([t.goes(), t.history.state.baseStep], [[], undefined]);
    assert.equal(t.history.state.baseBare, true, 'still no place to come back to');
  }
  const t = await tab({ framed: true }), order = [];
  await t.step.opened(win(order, 'one')).done();
  assert.deepEqual([t.goes(), t.index], [['go -1'], 0]);
  assert.equal(t.step.mayTraverse(false, 3, 60), true, 'outside a frame the history is its own');
});

test('X twice traverses once', async () => {
  const t = await tab(), order = [];
  const one = t.step.opened(win(order, 'one'));
  const first = one.done();
  await one.done();      // the second call waits for the same way back (DialogHost.js loads the page after it)
  assert.equal(t.index, 0);
  await first;
  assert.deepEqual([t.goes(), t.index], [['go -1'], 0]);
  assert.equal(t.history.scrollRestoration, 'manual', 'until the way back is over');
  await tick();
  assert.equal(t.history.scrollRestoration, 'auto');
});

test('a window opened right after X waits for the way back', async () => {
  const t = await tab(), order = [];
  const one = t.step.opened(win(order, 'one'));
  const gone = one.done();
  const two = t.step.opened(win(order, 'two'));
  await gone;
  await tick();
  assert.deepEqual(t.log.filter((l) => l !== 'replace'), ['push', 'go -1', 'push']);
  assert.deepEqual([t.index, t.history.state.baseStep, two.open], [1, 1, true]);
});

test('landing on a step without its window: a reload and Forward, framed and not', async () => {
  const step = { baseStep: 1 };
  const reload = await tab({ entries: [null, step], from: 1 });
  assert.deepEqual([reload.goes(), reload.index], [['go -1'], 0]);
  const on = await tab({ entries: [null, step, null], index: 1, from: 0 });
  assert.deepEqual([on.goes(), on.index], [['go 1'], 2]);
  for (const framed of [await tab({ framed: true, entries: [null, step], from: 1 }), await tab({ framed: true, entries: [null, step, null], index: 1, from: 0 })]) assert.deepEqual([framed.goes(), framed.index], [[], 1]);
  const t = await tab(), order = [];
  t.step.opened(win(order, 'one'));
  await t.press();
  await t.press(1);      // Forward onto the step, nothing after it
  assert.deepEqual([t.goes(), t.index], [['go -1'], 0]);
});

test('walk() skips the step of a dialog and keeps the step of a panel', async () => {
  const t = await tab(), order = [];
  t.step.opened(win(order, 'panel'));
  assert.equal(t.history.state.baseBare, true);
  t.step.opened({ ...win(order, 'side'), url: '/list?panel=1' });
  assert.equal(t.history.state.baseBare, false);
  const entries = [{ at: '/list' }, { at: '/list', step: true }, { at: '/other' }];
  assert.equal(walk(entries, 2)[0], entries[0]);
  const panel = [{ at: '/list' }, { at: '/list?panel=1', step: false }, { at: '/other' }];
  assert.equal(walk(panel, 2)[0], panel[1]);
});

test('closing a window is no page change for a soft navigation', async () => {
  const t = await tab(), order = [];
  t.step.opened({ ...win(order, 'side'), url: '/list?panel=1' });
  assert.equal(t.step.onlyWindow(0), true);
  await t.press();
  assert.equal(t.step.onlyWindow(1), false, 'from the page itself');
});

test('a page that holds frames shares its history too; an entry that must stay loses the address of its window', async () => {
  for (const kind of [{ framed: true }, { frames: 1 }]) {
    const t = await tab(kind);
    const panel = t.step.opened({ el: { isConnected: true }, close() {}, url: '/list?panel=3' });
    await tick();
    assert.equal(t.entry.url, '/list?panel=3');
    t.elsewhere();
    await panel.done();
    assert.deepEqual([t.goes(), t.entry.url, t.entry.state?.baseStep], [[], '/list', undefined]);
  }
});

test('the page under a window says it was left open, once; a window closed the usual way leaves no mark', async () => {
  const t = await tab();
  const one = t.step.opened({ el: { isConnected: true }, close() {} });
  await tick();
  assert.equal(t.history.scrollRestoration, 'manual');
  assert.equal(t.entry.state.baseStill, undefined, 'the mark is the page\'s, not the window\'s');
  await one.done();
  await tick();
  assert.deepEqual([t.history.scrollRestoration, t.entry.state.baseStill], ['auto', undefined]);
  const back = await tab({ entries: [{ baseStill: true }] });
  assert.deepEqual([back.step.leftOpen(), back.step.leftOpen(), back.history.scrollRestoration], [true, false, 'auto']);
});

test('a panel that was adopted after a reload and closed by Back leaves no mark either', async () => {
  const t = await tab({ framed: true, entries: [{ baseStill: true }, { baseStep: 1, baseBare: false }] });      // in a frame nothing moves by itself before the panel is adopted
  t.history.scrollRestoration = 'manual';
  t.step.opened({ el: { isConnected: true, querySelectorAll: () => [] }, close() {}, url: '/list?panel=3', adopt: true, under: '/list' });
  await t.press();
  await tick();
  assert.deepEqual([t.index, t.entry.state.baseStill, t.history.scrollRestoration], [0, undefined, 'auto']);
});
