// The word a phone keeps of the program in front (decision 1132), the page a program may say it shows, and when a pull reloads it. Run by DeskFrontTests in node.
import test from 'node:test';
import assert from 'node:assert/strict';
import { frontCookie, FRONT } from './DeskFront.js';
import { acceptAt } from './DeskOpenFilter.js';
import { mayPull, pullAt, PULL } from './FramePull.js';

const value = (cookie) => decodeURIComponent(cookie.slice(FRONT.length + 1, cookie.indexOf(';')));

test('the program in front is a session cookie of app, window address and page', () => {
  const cookie = frontCookie({ app: 'files', href: 'https://files.example.com/', at: 'https://files.example.com/a?b=1;c' }, true);
  assert.equal(value(cookie), 'files\nhttps://files.example.com/\nhttps://files.example.com/a?b=1;c');
  assert.equal(cookie.slice(cookie.indexOf(';')), '; Path=/; SameSite=Lax; Secure');
});

test('the home screen takes the cookie away, a long page address is left out', () => {
  for (const none of [null, undefined, { app: '' }]) assert.equal(frontCookie(none, false), `${FRONT}=; Max-Age=0; Path=/; SameSite=Lax`);
  assert.equal(value(frontCookie({ app: 'files', href: '/x', at: '/' + 'a'.repeat(3000) }, false)), 'files\n/x\n');
});

test('a page says where it stands only from its own frame and origin, in the one shape', () => {
  const frame = {}, origin = 'https://files.example.com';
  const say = (data, source = frame, from = origin) => acceptAt({ data, source, origin: from }, frame, origin);
  const url = origin + '/second';
  assert.deepEqual(say({ t: 'base.desk.at', url }), { kind: 'at', url });
  assert.equal(say({ t: 'base.desk.at', url }, {}), null);
  assert.equal(say({ t: 'base.desk.at', url }, frame, 'https://evil.example'), null);
  assert.equal(say({ t: 'base.desk.at', url: 'https://evil.example/second' }), null);
  assert.equal(say({ t: 'base.desk.at', url: 'javascript:alert(1)' }), null);
  assert.equal(say({ t: 'base.desk.at', url, more: 1 }), null);
  assert.equal(say({ t: 'base.desk.at', url: '/second' }), null);
});

test('a pull down reloads after enough way, a move up or sideways is none', () => {
  assert.equal(pullAt(0, PULL), true);
  assert.equal(pullAt(0, PULL - 1), false);
  assert.equal(pullAt(0, -1), null);
  assert.equal(pullAt(80, 100), null);
});

test('no pull over a scrolled list, a field or a surface that keeps the finger', () => {
  const el = (over = {}) => ({ scrollTop: 0, closest: () => null, parentElement: null, touch: 'auto', ...over });
  const style = (e) => ({ touchAction: e.touch });
  assert.equal(mayPull(el({ parentElement: el() }), style), true);
  assert.equal(mayPull(el({ parentElement: el({ scrollTop: 5 }) }), style), false);
  assert.equal(mayPull(el({ touch: 'none' }), style), false);
  assert.equal(mayPull(el({ closest: () => ({}) }), style), false);
  assert.equal(mayPull(el({ touch: 'pan-x pan-y' }), style), true);
});
