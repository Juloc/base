// The address a dialog may be fetched from (decision 483): this origin only, over http or https.
import test from 'node:test';
import assert from 'node:assert/strict';
import { dialogAssets, dialogUrl } from './DialogUrl.mjs';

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

test('the files of a card page that this page lacks are named once, and only files of this origin', () => {
  const base = 'https://app.example.com/items';
  assert.deepEqual(dialogAssets(['/a/1/c/Dropdown.js', '/a/1/c/Dropdown.js', '/a/1/kit.js', 'https://cdn.example.com/x.js', 'data:text/javascript,1'], ['/a/1/kit.js'], base), ['/a/1/c/Dropdown.js']);
  assert.deepEqual(dialogAssets([], [], base), []);
});
