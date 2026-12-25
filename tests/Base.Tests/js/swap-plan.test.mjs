// What <b-swap> decides without the page (decision 731).
import test from 'node:test';
import assert from 'node:assert/strict';
import { partNames, swappable, postable, fallback, replaceTarget, ledTo, pathTo, nodeAt, confirmed } from './SwapPlan.mjs';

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

test('a post that led to another page of this server is followed there, nothing else is', () => {
  const at = { redirected: true, ok: true, answerUrl: 'https://app.example/Player/7', pageUrl: 'https://app.example/title/1?a=1' };
  assert.equal(ledTo(at), 'https://app.example/Player/7');
  for (const no of [{ redirected: false }, { ok: false }, { answerUrl: 'https://app.example/title/1?a=2' }, { answerUrl: 'https://evil.example/Player/7' }, { answerUrl: 'nonsense' }]) assert.equal(ledTo({ ...at, ...no }), null, JSON.stringify(no));
});

test('a post in the background is saved only by the word of the server', () => {
  assert.equal(confirmed(204, '1'), true);
  for (const status of [0, 200, 204, 303, 401, 403, 500]) assert.equal(confirmed(status, null), false, String(status));
  assert.equal(confirmed(200, '1'), false);
});
