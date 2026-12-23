// The remote groups of the taskbar (decision 969) as pure functions, run by DeskTaskbarTests in node.
import test from 'node:test';
import assert from 'node:assert/strict';
import { nameFromId, Sessions, frontSession, sessionTarget, groupsOf, foldSteps, markOf, machineOf, pinMachine, closedMachines, MAX_MACHINES } from './DeskGroups.js';

const w = (id, app = 'mail', over = {}) => ({ id, app, title: '', min: false, ...over });
const make = (...list) => { const s = new Sessions(); for (const [id, windows, info] of list) s.set(id, id, windows, info); return s; };

test('a session without windows lives; only no list ends it', () => {
  const s = make(['a', []]);
  assert.equal(s.has('a'), true);
  assert.deepEqual(groupsOf(s)[0].programs, []);
  s.set('a', 'a', [w('1')]);
  s.set('a', 'a', []);
  assert.equal(s.has('a'), true);
  s.set('a', 'a', null);
  assert.equal(s.has('a'), false);
});

test('what a later telling leaves out stays', () => {
  const s = make(['a', [], { path: '/s/1', mark: { colour: 3, label: 'AB', kind: 'terminal' }, programs: [{ app: 'mail', name: 'Post' }] }]);
  s.set('a', 'a', [w('1')]);
  assert.equal(s.get('a').path, '/s/1');
  assert.deepEqual(markOf(s.get('a')), { colour: 3, label: 'AB', kind: 'terminal' });
  assert.equal(s.get('a').programs[0].name, 'Post');
});

test('names are made from ids when nobody gives one', () => {
  assert.equal(nameFromId('thunar.desktop'), 'Thunar');
  assert.equal(nameFromId('org.example.text-editor.desktop'), 'Text editor');
  assert.equal(nameFromId('mail'), 'Mail');
  const s = make(['a', [w('1', 'thunar.desktop'), w('2', 'mail'), w('3', 'files')], { programs: [{ app: 'mail', name: 'Post' }] }]);
  const p = groupsOf(s, { appName: (app) => (app === 'files' ? 'Files here' : '') })[0].programs;
  assert.deepEqual(p.map((x) => x.name), ['Thunar', 'Post', 'Files here']);
  assert.deepEqual(p.map((x) => x.title), ['Thunar', 'Post', 'Files here']);
});

test('a group per session, a program per window, in the person\'s order; a terminal shows tabs from two on', () => {
  const s = make(['a', [w('1'), w('2'), w('3')]], ['t', [w('1', 'xterm')], { mark: { kind: 'terminal' } }]);
  const [a, t] = groupsOf(s, { order: new Map([['a', ['3', '1']]]) });
  assert.deepEqual(a.programs.map((p) => p.id), ['2', '3', '1']);      // the never placed one keeps its place in front of the next placed one
  assert.deepEqual(t.programs, []);
  s.set('t', 't', [w('1', 'xterm'), w('2', 'xterm')]);
  assert.equal(groupsOf(s)[1].programs.length, 2);
});

test('two sessions of one machine stay apart in the order of the bar', () => {
  const s = make(['f1:c', [], { raw: 'c' }], ['f2:c', [], { raw: 'c' }]);
  assert.deepEqual(groupsOf(s).map((g) => g.key), ['g:c', 'g:c#2']);
});

test('the session in front: what was said, else the desk window\'s, else a hosted one behind the Remote window', () => {
  const s = make(['a', []], ['b', []], ['h', []]);
  s.use('b'); s.use('a');
  assert.equal(frontSession(s, { said: 'b', own: ['a'] }), 'b');
  assert.equal(frontSession(s, { said: 'gone', own: ['a', 'b'] }), 'a');
  assert.equal(frontSession(s, { hosted: ['h'] }), '');
  assert.equal(frontSession(s, { remoteFront: true, hosted: ['h'] }), 'h');
  assert.equal(frontSession(s, {}), '');
});

test('the front program is the last window in front of the session in front, unless minimised', () => {
  const s = make(['a', [w('1'), w('2')]]);
  assert.equal(s.activate('a', '9'), false);
  s.activate('a', '2');
  assert.deepEqual(groupsOf(s, { front: 'a' })[0].programs.map((p) => p.front), [false, true]);
  assert.deepEqual(groupsOf(s, { front: '' })[0].programs.map((p) => p.front), [false, false]);
  assert.equal(sessionTarget(s.get('a')).id, '2');
  s.set('a', 'a', [w('1', 'mail', { min: true }), w('3')]);
  assert.equal(sessionTarget(s.get('a')).id, '3');
  assert.equal(sessionTarget({ windows: [], last: '' }), null);
});

test('the longest unused groups fold first, then the app icons go, the front group last', () => {
  const s = make(['a', [w('1')]], ['b', [w('1')]], ['c', [w('1')]], ['bare', []]);
  s.use('b'); s.use('a'); s.use('c');
  assert.deepEqual(foldSteps(groupsOf(s, { front: 'c' })), [{ fold: 'b' }, { fold: 'a' }, { apps: true }, { fold: 'c' }]);
});

test('pinned machines: kept with their mark, at most twenty, pale only while closed', () => {
  const s = make(['a', [], { path: '/s/a', mark: { colour: 2 } }], ['b', []]);
  s.set('a', 'Office PC', []);
  const m = machineOf(s.get('a'), 'remote');
  assert.deepEqual(m, { app: 'remote', path: '/s/a', name: 'Office PC', colour: 2, label: 'OP', kind: 'desktop' });
  assert.equal(machineOf(s.get('b'), 'remote'), null);      // no path: it cannot be opened again
  assert.equal(machineOf(s.get('a'), ''), null);
  let list = pinMachine([], m, true);
  assert.deepEqual(pinMachine(list, m, true), list);
  assert.deepEqual(pinMachine(list, m, false), []);
  const full = Array.from({ length: MAX_MACHINES }, (_, i) => ({ ...m, path: '/p/' + i }));
  assert.equal(pinMachine(full, m, true), full);
  const other = { ...m, path: '/s/other' };
  assert.deepEqual(closedMachines([m, other], s, () => 'remote'), [other]);
  s.set('a', 'a', null);
  assert.deepEqual(closedMachines([m, other], s, () => 'remote'), [m, other]);
});
