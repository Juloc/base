// The marks at the right of the phone's status bar (decision 852), run by PhoneStatusTests in node: PhoneStatus.mjs is a copy of Components/DeskFrame/PhoneStatus.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { statusMarks } from './PhoneStatus.mjs';

test('a device that tells nothing shows nothing', () => {
  assert.deepEqual(statusMarks(), { battery: null, link: null });
  assert.deepEqual(statusMarks({ level: undefined, online: undefined }), { battery: null, link: null });
  assert.deepEqual(statusMarks({ level: NaN }), { battery: null, link: null });
});

test('the charge is a whole percent between 0 and 100', () => {
  assert.equal(statusMarks({ level: 0.784 }).battery.percent, 78);
  assert.equal(statusMarks({ level: 1.4 }).battery.percent, 100);
  assert.equal(statusMarks({ level: -0.2 }).battery.percent, 0);
});

test('a low battery is marked, unless it is charging', () => {
  assert.equal(statusMarks({ level: 0.15 }).battery.low, true);
  assert.equal(statusMarks({ level: 0.16 }).battery.low, false);
  assert.equal(statusMarks({ level: 0.05, charging: true }).battery.low, false);
  assert.equal(statusMarks({ level: 0.05, charging: true }).battery.charging, true);
});

test('the connection is on, off or not shown', () => {
  assert.equal(statusMarks({ online: true }).link, 'on');
  assert.equal(statusMarks({ online: false }).link, 'off');
  assert.equal(statusMarks({ online: null }).link, null);
});
