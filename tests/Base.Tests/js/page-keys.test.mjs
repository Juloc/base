// The guards of <b-keys> (PageKeys.js): which key presses it acts on.
import test from 'node:test';
import assert from 'node:assert/strict';
import { keyName, typing, ignored } from './PageKeys.mjs';

const free = { off: false, open: false, typing: false, arrows: false, active: true };
const press = (key, more) => ({ key, ctrlKey: false, metaKey: false, altKey: false, shiftKey: false, repeat: false, isComposing: false, defaultPrevented: false, ...more });

test('a letter, an arrow and ? have a name, nothing else', () => {
  assert.equal(keyName('T'), 't');
  assert.equal(keyName('c'), 'c');
  assert.equal(keyName('ArrowLeft'), 'left');
  assert.equal(keyName('?'), '?');
  for (const other of ['Enter', 'Tab', 'Escape', ' ', '1', 'ä', 'F5', undefined]) assert.equal(keyName(other), null);
});

test('a plain press is taken', () => {
  assert.equal(ignored(press('t'), free), false);
  assert.equal(ignored(press('T', { shiftKey: true }), free), false);
  assert.equal(ignored(press('?', { shiftKey: true }), free), false);
  assert.equal(ignored(press('ArrowRight'), free), false);
});

test('Ctrl, Cmd, Alt, a repeat, a composed text, a taken event and Shift with an arrow are left alone', () => {
  for (const more of [{ ctrlKey: true }, { metaKey: true }, { altKey: true }, { repeat: true }, { isComposing: true }, { defaultPrevented: true }])
    assert.equal(ignored(press('t', more), free), true, JSON.stringify(more));
  assert.equal(ignored(press('ArrowLeft', { shiftKey: true }), free), true);
});

test('nothing while the keys are off, something is open, the person types or another window is active', () => {
  for (const state of [{ off: true }, { open: true }, { typing: true }, { active: false }])
    for (const key of ['t', '?', 'ArrowLeft']) assert.equal(ignored(press(key), { ...free, ...state }), true, JSON.stringify(state) + key);
});

test('arrows are left to what uses them, letters are not', () => {
  assert.equal(ignored(press('ArrowLeft'), { ...free, arrows: true }), true);
  assert.equal(ignored(press('t'), { ...free, arrows: true }), false);
});

test('typing is a field, a dropdown or an editable text', () => {
  const el = (tagName, more) => ({ tagName, isContentEditable: false, getAttribute: () => null, ...more });
  for (const tag of ['INPUT', 'TEXTAREA', 'SELECT']) assert.equal(typing(el(tag)), true, tag);
  assert.equal(typing(el('DIV', { isContentEditable: true })), true);
  assert.equal(typing(el('DIV', { getAttribute: () => 'textbox' })), true);
  assert.equal(typing(el('BUTTON')), false);
  assert.equal(typing(el('A')), false);
  assert.equal(typing(null), false);
});
