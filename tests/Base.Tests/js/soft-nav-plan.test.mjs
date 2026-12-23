// What <b-softnav> decides without the page (SoftNavPlan.js).
import test from 'node:test';
import assert from 'node:assert/strict';
import { takes, good, assetPlan, ownStyle, finalUrl, bare } from './SoftNavPlan.mjs';

const PAGE = 'https://app.example/list';
const go = (change) => takes({ type: 'push', canIntercept: true, hashChange: false, download: null, formData: null, url: 'https://app.example/other', pageUrl: PAGE, shownUrl: PAGE, sameDocument: false, rel: null, target: null, keepOn: true, softened: false, ...change });

test('a get of this origin that would load a page is taken over while the bar says so', () => {
  assert.equal(go({}), true);
  assert.equal(go({ type: 'replace', url: PAGE }), true);
  assert.equal(go({ url: PAGE + '?q=a' }), true);        // a filter bar's get form
  assert.equal(go({ target: '_self' }), true);
});

test('everything else stays a plain load', () => {
  for (const change of [
    { keepOn: false }, { keepOn: false, softened: true }, { canIntercept: false }, { hashChange: true }, { download: '' }, { download: 'a.pdf' }, { formData: {} },
    { type: 'reload' }, { url: 'https://evil.example/' }, { url: 'http://app.example/other' }, { url: 'not a url' }, { rel: 'noopener external' }, { target: '_blank' }, { target: '_top' },
    { sameDocument: true },        // history.pushState and replaceState
  ]) assert.equal(go(change), false, JSON.stringify(change));
});

test('back and forward are taken over when they lead to other content than the one shown', () => {
  const back = { type: 'traverse', url: PAGE, shownUrl: 'https://app.example/other', sameDocument: true, keepOn: true };
  assert.equal(go(back), true);
  assert.equal(go({ ...back, keepOn: false, softened: true }), true);       // the bar was stopped: the content still has to follow the address
  assert.equal(go({ ...back, keepOn: false, softened: false }), false);
  assert.equal(go({ ...back, url: 'https://app.example/other#top' }), false);    // the same content: the browser's own
  assert.equal(go({ ...back, canIntercept: false }), false);
});

test('an answer replaces the page when it is html of this origin, good or a page that says what was wrong', () => {
  const ok = { status: 200, type: 'text/html; charset=utf-8', answerUrl: PAGE, pageUrl: PAGE };
  assert.equal(good(ok), true);
  assert.equal(good({ ...ok, status: 404 }), true);
  for (const bad of [{ status: 500 }, { status: 304 }, { type: 'application/json' }, { type: 'application/xhtml+xml' }, { type: null }, { answerUrl: 'https://evil.example/' }, { answerUrl: '' }])
    assert.equal(good({ ...ok, ...bad }), false, JSON.stringify(bad));
});

const file = (path, hash = 'a'.repeat(16)) => `/a/${hash}/${path}`;

test('the files the new head names and this page lacks are linked, the others are left', () => {
  const current = [file('tokens.css'), file('kit.css'), file('c/SoftNav.js')];
  const next = [...current, file('c/Table.css'), file('c/Table.js'), '/accent/00ff00.css', 'https://evil.example/x.js', '/somewhere.js'];
  assert.deepEqual(assetPlan(current, next), { stale: false, styles: [file('c/Table.css'), '/accent/00ff00.css'], scripts: [file('c/Table.js')] });
});

test('another hash for the same file means the server was updated', () => {
  const current = [file('kit.css'), file('c/SoftNav.js')];
  assert.equal(assetPlan(current, [file('kit.css', 'b'.repeat(16)), file('c/SoftNav.js')]).stale, true);
  assert.equal(assetPlan(current, current).stale, false);
});

test('only a page\'s own stylesheet and the accent are switched off elsewhere', () => {
  assert.equal(ownStyle(file('p/ItemsPage.css')), true);
  assert.equal(ownStyle('/accent/00ff00.css'), true);
  assert.equal(ownStyle(file('c/Table.css')), false);
  assert.equal(ownStyle(file('app.css')), false);
});

test('the address of a redirect is shown, with the fragment asked for', () => {
  assert.equal(finalUrl(PAGE, PAGE + '#x'), null);
  assert.equal(finalUrl('https://app.example/new', PAGE + '#x'), 'https://app.example/new#x');
  assert.equal(finalUrl('https://app.example/new', PAGE), 'https://app.example/new');
  assert.equal(bare(PAGE + '?a=1#x'), PAGE + '?a=1');
});
