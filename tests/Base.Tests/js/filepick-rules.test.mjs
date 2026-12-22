// What the file pick believes (decision 886, SEC-05): a message of the Files window only from its origin AND its own window, and hidden values of the shape of a ticket only.
import test from 'node:test';
import assert from 'node:assert/strict';
import { acceptMessage, pickValue, readPickValue, fits } from './FilePickRules.mjs';

const ORIGIN = 'https://files.example.com';
const FRAME = { name: 'frame' }, OTHER = { name: 'other window' };
const T1 = 'A'.repeat(43), T2 = 'b-_'.repeat(14) + 'c';
const good = (data) => ({ origin: ORIGIN, source: FRAME, data });
const pick = { type: 'base.files.pick', v: 1, files: [{ ticket: T1, name: 'a.pdf', size: 12, type: 'application/pdf' }] };

test('a message of the origin and of the frame is taken', () => {
  assert.deepEqual(acceptMessage(good(pick), ORIGIN, FRAME), { type: 'pick', files: [{ ticket: T1, name: 'a.pdf', size: 12, type: 'application/pdf' }] });
  assert.deepEqual(acceptMessage(good({ type: 'base.files.cancel', v: 1 }), ORIGIN, FRAME), { type: 'cancel' });
  assert.deepEqual(acceptMessage(good({ type: 'base.files.save', v: 1, slot: T2 }), ORIGIN, FRAME), { type: 'save', slot: T2 });
  assert.equal(acceptMessage({ origin: ORIGIN, source: OTHER, data: pick }, ORIGIN, FRAME, OTHER)?.type, 'pick', 'every window the dialog names is its own');
});

test('a message from another origin is ignored', () => {
  for (const origin of ['https://evil.example', 'https://files.example.com.evil.example', 'http://files.example.com', 'https://files.example.com:8443', '', null, undefined])
    assert.equal(acceptMessage({ origin, source: FRAME, data: pick }, ORIGIN, FRAME), null, String(origin));
});

test('a message from another window of the right origin is ignored', () => {
  assert.equal(acceptMessage({ origin: ORIGIN, source: OTHER, data: pick }, ORIGIN, FRAME), null);
  assert.equal(acceptMessage({ origin: ORIGIN, source: null, data: pick }, ORIGIN, FRAME), null);
  assert.equal(acceptMessage({ origin: ORIGIN, source: FRAME, data: pick }, ORIGIN, null, undefined), null, 'no own window: nobody is believed');
  assert.equal(acceptMessage(good(pick), '', FRAME), null, 'no origin known: nobody is believed');
});

test('the dialog makes two frames (Files and Google Drive): both are believed, a third window is not', () => {
  const DRIVE = { name: 'drive frame' };
  assert.equal(acceptMessage({ origin: ORIGIN, source: DRIVE, data: pick }, ORIGIN, FRAME, DRIVE)?.type, 'pick');
  assert.equal(acceptMessage(good(pick), ORIGIN, FRAME, DRIVE)?.type, 'pick');
  assert.equal(acceptMessage({ origin: ORIGIN, source: OTHER, data: pick }, ORIGIN, FRAME, DRIVE), null);
  assert.equal(acceptMessage({ origin: 'https://drive.example.com', source: DRIVE, data: pick }, ORIGIN, FRAME, DRIVE), null);
});

test('ready is taken from the own frame on the Files origin only', () => {
  const ready = { type: 'base.files.ready', v: 1 };
  assert.deepEqual(acceptMessage(good(ready), ORIGIN, FRAME), { type: 'ready' });
  assert.equal(acceptMessage({ origin: ORIGIN, source: OTHER, data: ready }, ORIGIN, FRAME), null, 'wrong window');
  assert.equal(acceptMessage({ origin: 'https://evil.example', source: FRAME, data: ready }, ORIGIN, FRAME), null, 'wrong origin');
  assert.equal(acceptMessage(good({ ...ready, v: 2 }), ORIGIN, FRAME), null);
});

test('a message of the wrong shape is ignored', () => {
  for (const bad of [null, 'x', 5, {}, { ...pick, v: 2 }, { ...pick, type: 'other' }, { ...pick, files: [] }, { ...pick, files: 'x' },
    { ...pick, files: [{ ticket: 'short', name: 'a', size: 1, type: '' }] }, { ...pick, files: [{ ticket: T1 + 'x', name: 'a', size: 1, type: '' }] },
    { ...pick, files: [{ ticket: T1, name: '', size: 1, type: '' }] }, { ...pick, files: [{ ticket: T1, name: 'a'.repeat(256), size: 1, type: '' }] },
    { ...pick, files: Array.from({ length: 51 }, () => ({ ticket: T1, name: 'a', size: 1, type: '' })) },
    { type: 'base.files.save', v: 1, slot: 'x' }, { type: 'base.files.save', v: 1 }])
    assert.equal(acceptMessage(good(bad), ORIGIN, FRAME), null, JSON.stringify(bad)?.slice(0, 60));
});

test('only files: with the shape of a ticket makes a hidden value', () => {
  assert.equal(pickValue('files', T1), 'files:' + T1);
  for (const [kind, id] of [['files', 'short'], ['files', T1 + '!'], ['files', ''], ['files', '../etc/passwd'], ['dev', T1], ['http', T1], ['', T1], ['files', null]])
    assert.equal(pickValue(kind, id), null, `${kind} ${id}`);
  assert.deepEqual(readPickValue('files:' + T1), { kind: 'files', id: T1 });
  assert.equal(readPickValue('javascript:alert(1)'), null);
  assert.equal(readPickValue('files'), null);
});

test('the accept list of a field filters the files of the device', () => {
  assert.equal(fits({ name: 'a.PDF', type: 'application/pdf' }, '.pdf'), true);
  assert.equal(fits({ name: 'a.png', type: 'image/png' }, 'image/*'), true);
  assert.equal(fits({ name: 'a.txt', type: 'text/plain' }, 'image/*,.pdf'), false);
  assert.equal(fits({ name: 'a.txt', type: 'text/plain' }, ''), true);
});
