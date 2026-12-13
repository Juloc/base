// What <b-swap> decides without the page (decision 627).
import test from 'node:test';
import assert from 'node:assert/strict';
import { partNames, swappable, postable, pathTo, nodeAt } from './SwapPlan.mjs';

const PAGE = 'https://app.example/today?x=1';

test('part names: valid ones, once each, in order, at most twenty', () => {
  assert.deepEqual(partNames('today side  today day-line'), ['today', 'side', 'day-line']);
  assert.deepEqual(partNames('Bad <x> ok.name_1 "q"'), ['ok.name_1']);
  assert.deepEqual(partNames(''), []);
  assert.deepEqual(partNames(null), []);
  assert.equal(partNames(Array.from({ length: 30 }, (_, i) => 'p' + i).join(' ')).length, 20);
  assert.deepEqual(partNames('a'.repeat(41)), []);
});

test('an answer is swapped only when it is a good html page of this origin and of this page', () => {
  const ok = { ok: true, type: 'text/html; charset=utf-8', answerUrl: 'https://app.example/today?added=3', pageUrl: PAGE };
  assert.equal(swappable(ok), true);
  for (const bad of [{ ok: false }, { type: 'application/json' }, { type: '' }, { type: null }, { answerUrl: 'https://app.example/signin' }, { answerUrl: 'https://evil.example/today' },
    { answerUrl: 'http://app.example/today' }, { answerUrl: 'not a url' }, { pageUrl: 'nope' }])
    assert.equal(swappable({ ...ok, ...bad }), false, JSON.stringify(bad));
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
