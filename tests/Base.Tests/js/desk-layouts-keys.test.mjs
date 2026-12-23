// The six layouts and their geometry, the drag zones, the arrow steps (decision 820), and the keys (decision 821): run by DeskTaskbarTests in node on copies of DeskLayouts.js and DeskKeys.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { ZONES, LAYOUTS, SNAPS, zoneRect, zoneAt, snapStep, fieldsOf } from './DeskLayouts.js';
import { DEFAULT_BINDINGS, resolveBindings, matchBinding, forbidden, isTextTarget } from './DeskKeys.js';

const AREAS = [{ x: 0, y: 0, w: 1440, h: 844 }, { x: 0, y: 0, w: 1001, h: 603 }, { x: 10, y: 20, w: 1366, h: 767 }, { x: 0, y: 0, w: 700, h: 301 }];

test('there are six layouts, the two extra ones are 2/3+1/3 and 1/3+2/3', () => {
  assert.deepEqual(LAYOUTS.map((l) => l.id), ['halves', 'thirds', 'quarters', 'twoone', 'onetwo', 'full']);
  assert.deepEqual(LAYOUTS.find((l) => l.id === 'twoone').zones, ['l23', 'third3']);
  assert.deepEqual(LAYOUTS.find((l) => l.id === 'onetwo').zones, ['third1', 'r23']);
  for (const z of fieldsOf().map((f) => f.zone)) assert.ok(SNAPS.includes(z), z + ' is a state the server keeps');
});

test('every layout fills the work area with no gap and no overlap', () => {
  for (const area of AREAS) {
    for (const layout of LAYOUTS) {
      const rects = layout.zones.map((z) => zoneRect(z, area));
      assert.ok(rects.every(Boolean), layout.id);
      const sum = rects.reduce((a, r) => a + r.w * r.h, 0);
      assert.equal(sum, area.w * area.h, `${layout.id} covers ${area.w}x${area.h} exactly`);
      for (const r of rects) { assert.ok(r.x >= area.x && r.y >= area.y && r.x + r.w <= area.x + area.w && r.y + r.h <= area.y + area.h, layout.id + ' stays inside'); }
      for (let i = 0; i < rects.length; i++) for (let j = i + 1; j < rects.length; j++) {
        const a = rects[i], b = rects[j];
        const overlap = Math.min(a.x + a.w, b.x + b.w) > Math.max(a.x, b.x) && Math.min(a.y + a.h, b.y + b.h) > Math.max(a.y, b.y);
        assert.equal(overlap, false, `${layout.id}: ${layout.zones[i]} and ${layout.zones[j]} do not overlap`);
      }
    }
  }
});

test('the whole area is a layout of its own and uses the work area, not more', () => {
  const area = { x: 0, y: 0, w: 1440, h: 844 };
  assert.deepEqual(zoneRect('max', area), area);
  assert.equal(zoneRect('nonsense', area), null);
});

test('dragging to an edge or corner chooses halves, quarters and the whole area, the middle chooses nothing', () => {
  const size = { width: 1440, height: 844 };
  assert.equal(zoneAt(3, 400, size), 'left');
  assert.equal(zoneAt(1437, 400, size), 'right');
  assert.equal(zoneAt(700, 2, size), 'max');
  assert.equal(zoneAt(3, 3, size), 'tl');
  assert.equal(zoneAt(1437, 3, size), 'tr');
  assert.equal(zoneAt(3, 841, size), 'bl');
  assert.equal(zoneAt(1437, 841, size), 'br');
  assert.equal(zoneAt(700, 400, size), null);
  assert.equal(zoneAt(700, 841, size), null);
});

test('the arrow keys step through the places like Win+arrow', () => {
  assert.equal(snapStep('normal', 'ArrowLeft'), 'left');
  assert.equal(snapStep('left', 'ArrowRight'), 'normal');
  assert.equal(snapStep('left', 'ArrowUp'), 'tl');
  assert.equal(snapStep('tl', 'ArrowDown'), 'left');
  assert.equal(snapStep('normal', 'ArrowUp'), 'max');
  assert.equal(snapStep('max', 'ArrowDown'), 'normal');
  assert.equal(snapStep('normal', 'ArrowDown'), 'min');
  assert.equal(snapStep('l23', 'ArrowLeft'), 'left');
});

test('no default key is a key of the browser or the system, and the known ones are refused', () => {
  for (const b of DEFAULT_BINDINGS) assert.equal(forbidden(b), '', b.id + ' is allowed');
  const no = (code, mods) => assert.notEqual(forbidden({ code, mods }), '', `${mods.join('+')}+${code} must be refused`);
  no('Tab', ['alt']);                       // Alt+Tab: the system's
  no('Tab', ['alt', 'shift']);
  no('Tab', ['ctrl']);                      // Ctrl+Tab: the browser's tabs
  no('Tab', ['ctrl', 'shift']);
  no('KeyW', ['ctrl']);                     // close the tab
  no('KeyT', ['ctrl']);
  no('KeyN', ['ctrl']);
  no('KeyR', ['ctrl']);
  no('KeyL', ['ctrl']);
  no('KeyT', ['ctrl', 'shift']);            // reopen a tab
  no('F5', []);
  no('F11', []);
  no('F4', ['alt']);                        // Alt+F4
  no('ArrowLeft', ['alt']);                 // back
  no('ArrowRight', ['alt']);                // forward
  no('KeyD', ['alt']);                      // the address bar
  no('KeyL', ['meta']);                     // the Windows or Command key
  no('Space', ['alt']);
  no('KeyE', ['ctrl', 'alt']);              // AltGr types a character
  no('KeyB', ['alt', 'shift']);             // the bookmarks bar
  no('Escape', ['alt', 'shift']);
  no('PageDown', ['ctrl']);
  assert.notEqual(forbidden({ code: '../x', mods: ['alt'] }), '');
  assert.notEqual(forbidden({ code: 'KeyA', mods: ['nonsense'] }), '');
});

test('an own key that belongs to the browser is ignored and the default stays; an own free key replaces it; null turns it off', () => {
  const defaults = resolveBindings();
  assert.equal(defaults.length, DEFAULT_BINDINGS.length);
  const bad = resolveBindings({ 'snap.left': { code: 'Tab', mods: ['alt'] }, layouts: { code: 'KeyW', mods: ['ctrl'] } });
  assert.deepEqual(bad.find((b) => b.id === 'snap.left'), defaults.find((b) => b.id === 'snap.left'));
  assert.deepEqual(bad.find((b) => b.id === 'layouts'), defaults.find((b) => b.id === 'layouts'));
  const own = resolveBindings({ layouts: { code: 'KeyG', mods: ['alt', 'shift'] }, full: null });
  assert.equal(own.find((b) => b.id === 'layouts').code, 'KeyG');
  assert.equal(own.find((b) => b.id === 'full'), undefined);
  // one key never does two things
  const clash = resolveBindings({ layouts: { code: 'ArrowLeft', mods: ['alt', 'shift'] } });
  assert.equal(clash.filter((b) => b.code === 'ArrowLeft' && b.mods.length === 2).length, 1);
  assert.equal(resolveBindings({ layouts: 'x', full: 5 }).length, defaults.length);
});

test('a key press is matched by its code and exactly its modifiers, AltGr never', () => {
  const list = resolveBindings();
  assert.equal(matchBinding(list, { code: 'ArrowLeft', altKey: true, shiftKey: true })?.id, 'snap.left');
  assert.equal(matchBinding(list, { code: 'ArrowLeft', altKey: true }), null);                         // Alt+Left is the browser's back
  assert.equal(matchBinding(list, { code: 'ArrowLeft', altKey: true, shiftKey: true, ctrlKey: true }), null);
  assert.equal(matchBinding(list, { code: 'Tab', altKey: true }), null);                                // Alt+Tab is never matched
  assert.equal(matchBinding(list, { code: 'KeyL', altKey: true, shiftKey: true, altGraph: true }), null);
  assert.equal(matchBinding(list, { code: 'KeyL', altKey: true, shiftKey: true })?.id, 'layouts');
});

test('a text field keeps its keys', () => {
  assert.equal(isTextTarget({ tagName: 'INPUT', type: 'text' }), true);
  assert.equal(isTextTarget({ tagName: 'INPUT' }), true);
  assert.equal(isTextTarget({ tagName: 'INPUT', type: 'search' }), true);
  assert.equal(isTextTarget({ tagName: 'TEXTAREA' }), true);
  assert.equal(isTextTarget({ tagName: 'SELECT' }), true);
  assert.equal(isTextTarget({ tagName: 'DIV', isContentEditable: true }), true);
  assert.equal(isTextTarget({ tagName: 'INPUT', type: 'checkbox' }), false);
  assert.equal(isTextTarget({ tagName: 'BUTTON' }), false);
  assert.equal(isTextTarget(null), false);
  assert.ok(ZONES.length === 11);
});
