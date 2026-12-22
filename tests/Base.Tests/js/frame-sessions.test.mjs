// The sessions programs tell from their frames are bound to the window that told them (Desk.js #fromProgram, #askRemote): run by DeskDockTests in node.
import test from 'node:test';
import assert from 'node:assert/strict';
import { FrameSessions } from './FrameSessions.js';

const alive = (wins) => (w) => wins.includes(w);

test('two windows with the same session id are two sessions; an ask goes to the window that told it, with its own id', () => {
  const f = new FrameSessions(), a = {}, b = {};
  const ka = f.tell(a, 'conn.1'), kb = f.tell(b, 'conn.1');
  assert.notEqual(ka, kb);
  assert.deepEqual(f.route(ka, alive([a, b])), { win: a, id: 'conn.1' });
  assert.deepEqual(f.route(kb, alive([a, b])), { win: b, id: 'conn.1' });
  assert.equal(f.owns(a, ka), true); assert.equal(f.owns(b, ka), false, 'window B cannot speak for the session of window A');
});

test('a closed window or a new page in it: its sessions are gone, an old row asks nobody', () => {
  const f = new FrameSessions(), a = {}, b = {};
  const ka = f.tell(a, 'conn.1'), kb = f.tell(b, 'other.1');
  assert.deepEqual(f.forget(a), [ka]);
  assert.equal(f.route(ka, alive([a, b])), null);
  assert.equal(f.has(ka), false);
  assert.deepEqual(f.route(kb, alive([a, b])), { win: b, id: 'other.1' });
  // the session was told again by the new page under the same id: the same key, and the old row of the menu (same key) now reaches the new page, which checks the id is its current one
  assert.equal(f.tell(a, 'conn.1'), ka);
});

test('a reconnect with a new id leaves the old id without a target', () => {
  const f = new FrameSessions(), a = {};
  const old = f.tell(a, 'conn.1');
  f.end(a, 'conn.1');
  const now = f.tell(a, 'conn.2');
  assert.equal(f.route(old, alive([a])), null);
  assert.deepEqual(f.route(now, alive([a])), { win: a, id: 'conn.2' });
});

test('a window that is no longer on the desk gets no ask, even before it is forgotten', () => {
  const f = new FrameSessions(), a = {};
  const k = f.tell(a, 'c.1');
  assert.equal(f.route(k, alive([])), null);
  assert.equal(f.route('f9:c.1', alive([a])), null, 'a made-up key');
  assert.equal(f.has('f9:c.1'), false, 'a session the host told by setSession keeps its own way (the desk-remote event)');
});
