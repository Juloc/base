import test from 'node:test';
import assert from 'node:assert/strict';
import { gathered, SPREAD_MS } from './MenuCountsPlan.js';

function make() {
  const page = { hidden: false, asks: 0, timers: [], done: null };
  page.plan = gathered({
    run: () => { page.asks++; return new Promise((resolve) => { page.done = resolve; }); },
    hidden: () => page.hidden,
    later: (fn, ms) => { page.timers.push({ fn, ms }); return page.timers.length; },
    cancel: () => { page.timers.length = 0; },
    random: () => 0.999999,
  });
  page.tick = () => page.timers.shift()?.fn();
  page.end = async () => { page.done(); await new Promise((r) => setImmediate(r)); };
  return page;
}

test('a burst of events is one ask after a wait of at most a second', async () => {
  const p = make();
  p.plan.signal(); p.plan.signal(); p.plan.signal();
  assert.equal(p.timers.length, 1);
  assert.ok(p.timers[0].ms < SPREAD_MS && p.timers[0].ms >= 0);
  p.tick();
  assert.equal(p.asks, 1);
  await p.end();
  assert.equal(p.timers.length, 0);
});

test('events during an ask bring exactly one more', async () => {
  const p = make();
  p.plan.signal(); p.tick();
  p.plan.signal(); p.plan.signal();
  assert.equal(p.timers.length, 0);
  await p.end();
  assert.equal(p.timers.length, 1);
  p.tick();
  assert.equal(p.asks, 2);
});

test('a hidden page asks nothing and asks once when it is shown again', () => {
  const p = make();
  p.hidden = true;
  p.plan.signal(); p.plan.signal();
  assert.equal(p.timers.length, 0);
  p.plan.shown();                       // still hidden
  assert.equal(p.timers.length, 0);
  p.hidden = false;
  p.plan.shown(); p.plan.shown();
  assert.equal(p.timers.length, 1);
});

test('a page hidden during the wait asks when it is shown', () => {
  const p = make();
  p.plan.signal();
  p.hidden = true; p.tick();
  assert.equal(p.asks, 0);
  p.hidden = false; p.plan.shown(); p.tick();
  assert.equal(p.asks, 1);
});

test('a page that goes away asks nothing more', () => {
  const p = make();
  p.plan.signal();
  p.plan.stop();
  p.plan.signal();
  assert.equal(p.timers.length, 0);
});
