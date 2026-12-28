// The address a dialog may be fetched from (decision 483): this origin only, over http or https.
import test from 'node:test';
import assert from 'node:assert/strict';
import { dialogUrl, isDialogPage } from './DialogUrl.mjs';

const BASE = 'https://app.example/list?x=1';

test('an address of this origin gives its path and query', () => {
  assert.equal(dialogUrl('/items/new', BASE), '/items/new');
  assert.equal(dialogUrl('https://app.example/items/1/edit?back=%2F', BASE), '/items/1/edit?back=%2F');
  assert.equal(dialogUrl('edit', 'https://app.example/items/1/'), '/items/1/edit');
});

test('another origin, another scheme or another port is refused', () => {
  for (const bad of ['https://evil.example/items/new', '//evil.example/x', 'http://app.example/x', 'https://app.example:8443/x', 'https://app.example.evil.example/x',
    'javascript:alert(1)', 'data:text/html,<p>x</p>', 'blob:https://app.example/1', 'mailto:a@example.com', 'https://app.example@evil.example/x', '', null, undefined, 5])
    assert.equal(dialogUrl(bad, BASE), null, String(bad));
});

test('a very long address is refused', () => {
  assert.equal(dialogUrl('/x?' + 'a'.repeat(3000), BASE), null);
});

test('a dialog page is told by its path, not by its query', () => {
  const pages = ['^/people/new/?$', '^/people/[0-9a-f-]{32,36}/role/?$'];
  assert.equal(isDialogPage('/people/new?from=/start', pages), true);
  assert.equal(isDialogPage('/People/New/', pages), true);
  assert.equal(isDialogPage('/people/00000000-0000-7000-8000-000000000001/role', pages), true);
  assert.equal(isDialogPage('/people', pages), false);
  assert.equal(isDialogPage('/list?to=/people/new', pages), false);
});
