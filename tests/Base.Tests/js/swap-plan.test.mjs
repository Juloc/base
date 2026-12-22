// What <b-swap> decides without the page (decision 731).
import test from 'node:test';
import assert from 'node:assert/strict';
import { partNames, swappable, postable, fallback, replaceTarget, pathTo, nodeAt, latestOnly, LIVE_PAUSE } from './SwapPlan.mjs';

const PAGE = 'https://app.example/today?x=1';

test('part names: valid ones, once each, in order, at most twenty', () => {
  assert.deepEqual(partNames('today side  today day-line'), ['today', 'side', 'day-line']);
  assert.deepEqual(partNames('Bad <x> ok.name_1 "q"'), ['ok.name_1']);
  assert.deepEqual(partNames(''), []);
  assert.deepEqual(partNames(null), []);
  assert.equal(partNames(Array.from({ length: 30 }, (_, i) => 'p' + i).join(' ')).length, 20);
  assert.deepEqual(partNames('a'.repeat(41)), []);
});

test('an answer is read as a page when it is html of this origin, of any status (a 4xx page with field errors too)', () => {
  const ok = { type: 'text/html; charset=utf-8', answerUrl: 'https://app.example/today?added=3', pageUrl: PAGE };
  assert.equal(swappable(ok), true);
  assert.equal(swappable({ ...ok, answerUrl: 'https://app.example/today/add' }), true);
  for (const bad of [{ type: 'application/json' }, { type: '' }, { type: null }, { answerUrl: 'https://evil.example/today' }, { answerUrl: 'http://app.example/today' }, { answerUrl: 'not a url' }, { pageUrl: 'nope' }])
    assert.equal(swappable({ ...ok, ...bad }), false, JSON.stringify(bad));
});

test('after a rejected fetch, never post again: only a fault before anything was sent submits the form', () => {
  assert.equal(fallback({ sent: false }), 'submit');
  assert.equal(fallback({ sent: true }), 'reload');
  assert.equal(fallback({}), 'submit');
});

test('the history takes the answer address only when the path is the page and the query differs', () => {
  assert.equal(replaceTarget('https://app.example/today?added=3', 'https://app.example/today?x=1#top'), '/today?added=3#top');
  assert.equal(replaceTarget('https://app.example/today?x=1', PAGE), null);
  assert.equal(replaceTarget('https://app.example/other?x=2', PAGE), null);
  assert.equal(replaceTarget('https://evil.example/today?x=2', PAGE), null);
  assert.equal(replaceTarget('nope', PAGE), null);
});

test('a form is posted in the background only when it is a post to this origin without a file', () => {
  const form = { method: 'post', action: '/today/tick', pageUrl: PAGE, enctype: 'application/x-www-form-urlencoded', hasFile: false };
  assert.equal(postable(form), true);
  assert.equal(postable({ ...form, action: '' }), true);
  for (const bad of [{ method: 'get' }, { hasFile: true }, { enctype: 'multipart/form-data' }, { action: 'https://evil.example/x' }, { action: '//evil.example/x' }, { action: 'http://app.example/x' }])
    assert.equal(postable({ ...form, ...bad }), false, JSON.stringify(bad));
});

// a tiny tree: part > [a, ul > [li, li > button]]
const node = (name, ...kids) => { const n = { name, parentNode: null, childNodes: kids }; for (const k of kids) k.parentNode = n; return n; };

test('the focus path leads from a part to a node and finds the same place in the new part', () => {
  const button = node('button');
  const part = node('part', node('a'), node('ul', node('li'), node('li', button)));
  const path = pathTo(part, button);
  assert.deepEqual(path, [1, 1, 0]);
  assert.equal(pathTo(part, part).length, 0);
  assert.equal(pathTo(part, node('stranger')), null);
  const fresh = node('part', node('a'), node('ul', node('li'), node('li', node('button'))));
  assert.equal(nodeAt(fresh, path).name, 'button');
  assert.equal(nodeAt(node('part', node('a')), path), null);
});

test('a live form: an older answer never overwrites a newer one, whatever order they arrive in, and the older ask is aborted', async () => {
  const asks = [];
  const taken = [];
  const failed = [];
  const run = latestOnly((signal) => new Promise((resolve, reject) => asks.push({ signal, resolve, reject })), (a) => taken.push(a), () => failed.push(1));
  const first = run();
  const second = run();
  assert.equal(asks[0].signal.aborted, true);
  asks[1].resolve('new');
  asks[0].resolve('old');
  await Promise.all([first, second]);
  assert.deepEqual(taken, ['new']);
  // a late failure of an old ask (the abort) says nothing
  const third = run();
  const fourth = run();
  asks[2].reject(new Error('aborted'));
  asks[3].resolve('newest');
  await Promise.all([third, fourth]);
  assert.deepEqual(taken, ['new', 'newest']);
  assert.equal(failed.length, 0);
});

test('a live form: only the newest ask that fails, or whose answer cannot be used, says so', async () => {
  let failed = 0;
  await latestOnly(async () => { throw new Error('offline'); }, () => {}, () => failed++)();
  await latestOnly(async () => 'x', () => { throw new Error('not the page'); }, () => failed++)();
  assert.equal(failed, 2);
  assert.equal(LIVE_PAUSE, 250);
});
