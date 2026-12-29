// The filter of the desk's "open a window" messages (decision 501), run by DeskDockTests in node: DeskOpenFilter.mjs is a copy of Components/DeskFrame/DeskOpenFilter.js.
import test from 'node:test';
import assert from 'node:assert/strict';
import { appFor, acceptBack, acceptAsk, wantsKeys, allowOf, placeAllowed, acceptOpen, cleanTitle, cleanUrl, MAX_TITLE } from './DeskOpenFilter.mjs';

const APP = 'https://remote.example';
const frame = {};                       // stands for the contentWindow of the app's iframe
const open = (data, over = {}) => ({ data: { t: 'base.desk.open', ...data }, origin: APP, source: frame, ...over });
const ok = (event, origin = APP, win = frame) => acceptOpen(event, win, origin);

test('a good message gives the address at the app origin and the clean title', () => {
  assert.deepEqual(ok(open({ url: '/sessions/7', title: 'Session 7' })), { kind: 'open', url: 'https://remote.example/sessions/7', title: 'Session 7' });
  assert.deepEqual(ok(open({ url: 'https://remote.example/a?b=1#c' })), { kind: 'open', url: 'https://remote.example/a?b=1#c', title: '' });
  assert.deepEqual(ok({ data: { t: 'base.desk.title', title: ' New ' }, origin: APP, source: frame }), { kind: 'title', title: 'New' });
});

// ---- a page of the desk's own server asks for an app of the desk (decision 1049) ----
const DESK = 'https://desk.example.com';
const TILES = { origin: DESK, apps: [{ id: 'notes', href: 'https://notes.example.com/' }, { id: 'mail', href: 'https://mail.example.com/' }] };
const app = (url, origin = DESK) => acceptOpen({ data: { t: 'base.desk.app', url, title: '' }, origin, source: frame }, frame, origin, TILES);

test('an app is asked for: only the desk origin asks, only an address of a tile is taken', () => {
  assert.equal(app('https://notes.example.com/n/1', 'https://notes.example.com'), null);      // a foreign origin asks
  assert.equal(app('https://evil.example.com/'), null);      // the desk's own origin, an unknown address
  assert.equal(app('/n/1'), null);
  assert.equal(app('javascript:alert(1)'), null);
  assert.equal(app('https://' + 'u@notes.example.com/'), null);
  assert.deepEqual(app('https://notes.example.com/n/1'), { kind: 'app', app: 'notes', url: 'https://notes.example.com/n/1', title: '' });
  assert.equal(acceptOpen({ data: { t: 'base.desk.app', url: 'https://notes.example.com/' }, origin: DESK, source: frame }, frame, DESK), null);      // without the tiles nothing
});

test('a message from another window is dropped, also with the right origin', () => {
  assert.equal(ok(open({ url: '/x' }, { source: {} })), null);
  assert.equal(ok(open({ url: '/x' }, { source: null })), null);
  assert.equal(ok(open({ url: '/x' }), APP, null), null);
});

test('a message from another origin is dropped', () => {
  for (const origin of ['https://evil.example', 'http://remote.example', 'https://remote.example:8443', 'null', '', undefined])
    assert.equal(ok(open({ url: '/x' }, { origin })), null, String(origin));
  assert.equal(ok(open({ url: '/x' }), 'null'), null);
  assert.equal(ok(open({ url: '/x' }, { origin: '' }), ''), null);
});

test('an address of another origin, a scheme that is not http(s), a user or a space is refused', () => {
  for (const url of ['https://evil.example/', '//evil.example/x', 'http://remote.example/', 'https://remote.example.evil.example/', ['https:', '', 'a:b' + String.fromCharCode(64) + 'remote.example/'].join('/'), 'javascript:alert(1)',
    'JaVaScRiPt:alert(1)', 'data:text/html,<b>x</b>', 'blob:https://remote.example/1', 'file:///etc/passwd', '/a b', '/a\nb', '', 5, null, undefined, {}, ['/x']])
    assert.equal(ok(open({ url })), null, String(url));
  assert.equal(cleanUrl('/' + 'a'.repeat(2100), APP), null);
});

test('the title is plain text of at most 120 characters', () => {
  const long = ok(open({ url: '/x', title: 'é'.repeat(500) }));
  assert.equal(Array.from(long.title).length, MAX_TITLE);
  assert.equal(cleanTitle('a\u0000b\nc'), 'a b c');
  assert.equal(ok(open({ url: '/x', title: 7 })), null);
  assert.equal(ok({ data: { t: 'base.desk.title' }, origin: APP, source: frame }), null);
  assert.equal(cleanTitle('😀'.repeat(200)).length, MAX_TITLE * 2);        // not cut in the middle of a character
});

test('the shape is fixed: other types, arrays and odd prototypes are dropped', () => {
  for (const data of [null, 'x', 5, [], { t: 'base.dock', items: [] }, { t: 'base.desk.nope' }, Object.create({ t: 'base.desk.open', url: '/x' })])
    assert.equal(ok({ data, origin: APP, source: frame }), null);
});

test('a place is decoded and compared without case, by whole segments', () => {
  for (const bad of ['/%73ign-out', '/%61pi/x', '/Desk', '/desk/', '/API/x', '/sign-in', '/connect', '/connect/x', '/oidc/a', '/.well-known/x', '/a%2F%2Fb', '/a%5Cb', '/a%00b', '/%E0%A4%A', '//x'])
    assert.equal(placeAllowed(bad, '/desk'), false, bad);
  for (const good of ['/', '/hosts', '/connections', '/sign-in-help', '/apis'])
    assert.equal(placeAllowed(good, '/desk'), true, good);
});

// ---- a program with sessions of other machines (base.desk.hello / session / front / bar) ----
const msg = (data, over = {}) => ({ data, origin: APP, source: frame, ...over });
const win = (id, extra = {}) => ({ id, app: 'thunar.desktop', title: 'Files', min: false, ...extra });

test('session messages need the window\'s own frame and exact origin, like every other', () => {
  const good = msg({ t: 'base.desk.session', id: 'conn.1', name: 'Office PC', windows: [win('101')] });
  assert.equal(ok(good).kind, 'session');
  assert.equal(ok({ ...good, source: {} }), null);
  assert.equal(ok({ ...good, source: null }), null);
  for (const origin of ['https://evil.example', 'http://remote.example', 'https://remote.example:8443', 'null', '']) assert.equal(ok({ ...good, origin }), null, origin);
  assert.equal(ok(msg({ t: 'base.desk.hello' }), 'https://evil.example'), null);
  assert.deepEqual(ok(msg({ t: 'base.desk.hello' })), { kind: 'hello' });
});

test('a session is read whole or not at all: ids of a fixed shape, plain text, a cap on every list', () => {
  const s = (over) => ok(msg({ t: 'base.desk.session', id: 'conn.1', name: 'Office PC', windows: [win('101'), win('102', { min: true })], ...over }));
  assert.deepEqual(s({}), { kind: 'session', id: 'conn.1', name: 'Office PC', windows: [{ id: '101', app: 'thunar.desktop', title: 'Files', min: false }, { id: '102', app: 'thunar.desktop', title: 'Files', min: true }], pins: null, path: null, mark: null, programs: null });
  for (const id of ['', 'a b', '../x', 'x'.repeat(65), 5, null, undefined, {}]) assert.equal(s({ id }), null, String(id));
  for (const windows of [undefined, null, {}, 'x', [win('1'), { id: '../../x', app: 'a' }], [win('1'), win('1')], [{ id: '1', app: 'a', title: 5 }], [{ id: '1', app: 'a', min: 'yes' }], [{ id: 1, app: 'a' }], Array.from({ length: 65 }, (_, i) => win(String(i)))])
    assert.equal(s({ windows }), null, JSON.stringify(windows)?.slice(0, 60));
  assert.equal(s({ name: 5 }), null);
  assert.equal(Array.from(s({ name: 'n'.repeat(300) }).name).length, 80);
  assert.equal(s({ windows: [win('1', { title: 'a\u0000<b>x</b>\u2028' })] }).windows[0].title, 'a <b>x</b>');      // text, set by textContent
  assert.deepEqual(s({ windows: [] }).windows, []);
  assert.deepEqual(ok(msg({ t: 'base.desk.session', id: 'conn.1', end: true })), { kind: 'session', id: 'conn.1', end: true });
});

test('pins: optional, in their order, programs of a fixed shape', () => {
  const s = (pins) => ok(msg({ t: 'base.desk.session', id: 'c.1', name: 'n', windows: [], pins }));
  assert.deepEqual(s([{ app: 'b.desktop', title: 'B' }, { app: 'a.desktop' }]).pins, [{ app: 'b.desktop', title: 'B' }, { app: 'a.desktop', title: '' }]);
  for (const pins of [null, 'x', [{ app: 'a b' }], [{ app: 'a' }, { app: 'a' }], [{ app: 'a', title: 1 }], Array.from({ length: 33 }, (_, i) => ({ app: 'a' + i }))]) assert.equal(s(pins), null, JSON.stringify(pins)?.slice(0, 40));
});

test('front and bar have fixed shapes too', () => {
  assert.deepEqual(ok(msg({ t: 'base.desk.front', id: 'c.1', win: '101' })), { kind: 'front', id: 'c.1', win: '101' });
  assert.equal(ok(msg({ t: 'base.desk.front', id: 'c.1', win: 101 })), null);
  const bar = (tools) => ok(msg({ t: 'base.desk.bar', tools }));
  assert.deepEqual(bar([{ id: 'session', label: 'Sessions: PC', text: 'PC', dot: 'ok', pill: true, chevron: true }, { id: 'windows', icon: 'grid', label: 'Windows', text: 'Windows', count: 3 }]).tools,
    [{ id: 'session', label: 'Sessions: PC', text: 'PC', dot: 'ok', chevron: true, pill: true }, { id: 'windows', label: 'Windows', text: 'Windows', icon: 'grid', count: 3, chevron: false, pill: false }]);
  assert.deepEqual(bar([]).tools, []);
  // a picture this desk does not know falls away alone: a newer program keeps its bar (decision 971)
  for (const icon of ['skull', '../x', '<svg>']) assert.deepEqual(bar([{ id: 'x', label: 'a', icon }]).tools, [{ id: 'x', label: 'a', text: '', chevron: false, pill: false }]);
  assert.deepEqual(bar([{ id: 'pc', label: 'Dev', text: 'Dev', pill: true, mark: { colour: 4, label: 'DEV', kind: 'desktop', x: 1 } }, { id: 'files', icon: 'folder', label: 'Files', part: 40 }, { id: 'net', label: 'Link', text: '18 ms', end: true, tone: 'warn' },
    { id: 'add', icon: 'plus', label: 'Computer', text: 'Computer', go: true, on: false }]).tools, [
    { id: 'pc', label: 'Dev', text: 'Dev', chevron: false, pill: true, mark: { colour: 4, label: 'DEV', kind: 'desktop' } }, { id: 'files', label: 'Files', text: '', icon: 'folder', chevron: false, pill: false, part: 40 },
    { id: 'net', label: 'Link', text: '18 ms', chevron: false, pill: false, end: true, tone: 'warn' }, { id: 'add', label: 'Computer', text: 'Computer', icon: 'plus', chevron: false, pill: false, go: true }]);
  for (const tools of [null, [{ id: 'x' }], [{ id: 'X', label: 'a' }], [{ id: 'x', label: 'a', icon: 5 }], [{ id: 'x', label: 'a', go: 1 }], [{ id: 'x', label: 'a', part: 101 }], [{ id: 'x', label: 'a', tone: 'red' }], [{ id: 'x', label: 'a', count: -1 }], [{ id: 'x', label: 'a', count: 1.5 }],
    [{ id: 'x', label: 'a', dot: 'red' }], [{ id: 'x', label: 'a', pill: 'yes' }], [{ id: 'x', label: 'a' }, { id: 'x', label: 'b' }], Array.from({ length: 13 }, (_, i) => ({ id: 't' + i, label: 'a' }))])
    assert.equal(bar(tools), null, JSON.stringify(tools)?.slice(0, 60));
});

test('a program in a window may use its full screen and write the clipboard; the microphone and reading the clipboard only when its window names them, and nothing else ever', () => {
  assert.equal(allowOf(undefined), 'fullscreen; clipboard-write');
  assert.equal(allowOf('microphone clipboard-read microphone'), 'fullscreen; clipboard-write; microphone; clipboard-read');
  assert.equal(allowOf('autoplay microphone'), 'fullscreen; clipboard-write; autoplay; microphone');
  assert.equal(allowOf('camera; geolocation *'), 'fullscreen; clipboard-write');
  assert.equal(allowOf('keys'), 'fullscreen; clipboard-write');          // no right of the frame: the desk holds the keys
  assert.equal(wantsKeys('microphone keys'), true);
  assert.equal(wantsKeys('keyslock'), false);
  assert.equal(wantsKeys(undefined), false);
});

test('the wish for all keys: true or false from the own frame and origin, nothing else', () => {
  assert.deepEqual(ok(msg({ t: 'base.desk.keys', all: true })), { kind: 'keys', all: true });
  assert.deepEqual(ok(msg({ t: 'base.desk.keys', all: false })), { kind: 'keys', all: false });
  for (const all of [undefined, null, 1, 'true', {}, []]) assert.equal(ok(msg({ t: 'base.desk.keys', all })), null, String(all));
  assert.equal(ok({ ...msg({ t: 'base.desk.keys', all: true }), source: {} }), null);
  for (const origin of ['https://evil.example', 'http://remote.example', 'null', '']) assert.equal(ok({ ...msg({ t: 'base.desk.keys', all: true }), origin }), null, origin);
});

// ---- decision 969: path, mark and programs of a session ----

const told = (over) => ok(msg({ t: 'base.desk.session', id: 'c.1', name: 'PC', windows: [], ...over }));
const PNG = 'data:image/png;base64,iVBORw0KGgo=';

test('the path of a session is a plain path of its app; anything else falls away alone', () => {
  assert.equal(told({ path: '/s/7?x=1' }).path, '/s/7?x=1');
  for (const path of ['//evil.example/x', 'https://evil.example/', 'javascript:alert(1)', 's/7', '/a//b', '/a\\b', '/a b', '/a\u0000b', '/' + 'x'.repeat(300), 7, null, {}]) {
    const got = told({ path });
    assert.equal(got.path, null, String(path).slice(0, 40));
    assert.equal(got.kind, 'session');
  }
  assert.equal(told({ path: '/' + 'x'.repeat(299) }).path.length, 300);
});

test('the mark: a colour 0 to 9, at most three visible characters, two kinds', () => {
  assert.deepEqual(told({ mark: { colour: 4, label: 'PC', kind: 'terminal' } }).mark, { colour: 4, label: 'PC', kind: 'terminal' });
  assert.equal(told({ mark: { label: 'DEV' } }).mark.label, 'DEV');
  for (const colour of [-1, 10, 1.5, '3', null]) assert.equal(told({ mark: { colour } }).mark.colour, null, String(colour));
  for (const label of ['abcd', 'a'.repeat(9), '<b>x</b>', 'a\u0007', 5]) assert.equal(told({ mark: { label } }).mark.label, '', String(label));
  assert.equal(told({ mark: { kind: 'url(x)' } }).mark.kind, 'desktop');
  for (const mark of ['x', 5, [], null]) assert.equal(told({ mark }).mark, null);
});

test('programs: names stay text, only a small PNG is a picture, the list is capped', () => {
  const got = told({ programs: [{ app: 'a.desktop', name: '<img src=x onerror=alert(1)>', icon: PNG }, { app: 'b', icon: 'data:image/svg+xml;base64,PHN2Zz4=' }, { app: 'c', icon: 'https://evil.example/a.png' },
    { app: 'd', icon: '//evil.example/a.png' }, { app: 'e', icon: PNG + 'A'.repeat(16 * 1024) }, { app: 'f', icon: PNG + '")<x' }, { app: 'g', name: 'n'.repeat(500), icon: 7 }] });
  assert.equal(got.programs[0].name, '<img src=x onerror=alert(1)>');       // the desk writes textContent only
  assert.equal(got.programs[0].icon, PNG);
  assert.deepEqual(got.programs.slice(1).map((p) => p.icon), ['', '', '', '', '', '']);
  assert.equal(got.programs[1].name, '');
  assert.equal(got.programs[6].name.length, 80);
  for (const programs of ['x', [{ app: '../x' }], [{ app: 'a' }, { app: 'a' }], [{ app: 'a', name: 1 }], Array.from({ length: 81 }, (_, i) => ({ app: 'a' + i }))]) assert.equal(told({ programs }), null, JSON.stringify(programs).slice(0, 40));
  assert.equal(told({ programs: Array.from({ length: 80 }, (_, i) => ({ app: 'a' + i })) }).programs.length, 80);
});

// ---- the fields of decision 1047: tray, open, meter, give, colour, the new icons; each wrong one falls away alone, the bar stays ----
const barOf = (tool) => acceptOpen(msg({ t: 'base.desk.bar', tools: [{ id: 'a', label: 'A', ...tool }] }), frame, APP);
const HOSTILE = [undefined, null, '', ' ', '1', -1, 1.5, 101, 1e308, -Infinity, Infinity, NaN, true, false, [], [1], {}, { valueOf: () => 1 }, '<img src=x onerror=alert(1)>', 'x'.repeat(100000), 'a b', '__proto__'];

test('tray: a name of the shape of a tool id, else the field alone falls away', () => {
  assert.equal(barOf({ tray: 'menu' }).tools[0].tray, 'menu');
  assert.equal(barOf({ tray: 'a'.repeat(32) }).tools[0].tray, 'a'.repeat(32));
  for (const tray of [...HOSTILE, 'a'.repeat(33), 'Menu', 'a"b', 'a.b']) {
    const got = barOf({ tray });
    if (tray === '1') continue;      // a digit is a name too
    assert.ok(got, 'the bar stays for ' + String(tray).slice(0, 20));
    assert.ok(!('tray' in got.tools[0]), String(tray).slice(0, 20));
  }
});

test('open: true alone', () => {
  assert.equal(barOf({ open: true }).tools[0].open, true);
  for (const open of HOSTILE.filter((x) => x !== true)) assert.ok(!('open' in barOf({ open }).tools[0]), String(open).slice(0, 20));
});

test('meter: a finite number from 0 to 100', () => {
  for (const meter of [0, 1.5, 42, 100]) assert.equal(barOf({ meter }).tools[0].meter, meter);
  for (const meter of HOSTILE.filter((x) => x !== 1.5)) {
    if (typeof meter === 'number' && meter >= 0 && meter <= 100) continue;
    assert.ok(!('meter' in barOf({ meter }).tools[0]), String(meter).slice(0, 20));
  }
});

test('give: a whole number from 1 to 9', () => {
  for (const give of [1, 5, 9]) assert.equal(barOf({ give }).tools[0].give, give);
  for (const give of [...HOSTILE, 0, 10, 2.5]) assert.ok(!('give' in barOf({ give }).tools[0]), String(give).slice(0, 20));
});

test('colour: 0 to 9, only on a tool with go', () => {
  for (const colour of [0, 9]) assert.equal(barOf({ go: true, colour }).tools[0].colour, colour);
  assert.ok(!('colour' in barOf({ colour: 3 }).tools[0]));
  for (const colour of [...HOSTILE, 10, 'red', 'cat-1']) {
    if (colour === -1 || colour === 1.5 || colour === 101 || typeof colour !== 'number') assert.ok(!('colour' in barOf({ go: true, colour }).tools[0]), String(colour).slice(0, 20));
  }
});

test('the signs of a load are known; a field the desk does not know is dropped, never the bar', () => {
  for (const icon of ['cpu', 'memory', 'disk', 'plug']) assert.equal(barOf({ icon }).tools[0].icon, icon);
  const unknown = barOf({ icon: 'no-such-picture' });
  assert.ok(unknown && !('icon' in unknown.tools[0]), 'an unknown picture costs only the picture');
  const got = barOf({ frobnicate: 'x', style: 'color:red', className: 'd-wgo', html: '<b>', url: 'https://example.com/x' });
  assert.deepEqual(got.tools[0], { id: 'a', label: 'A', text: '', chevron: false, pill: false });
});

test('a page says whether it can go back: only its own window at its own origin, exactly {t, can} (decision 1061)', () => {
  const back = (data, over = {}, origin = APP, win = frame) => acceptBack({ data, origin: APP, source: frame, ...over }, win, origin);
  assert.deepEqual(back({ t: 'base.desk.back', can: true }), { kind: 'back', can: true });
  assert.deepEqual(back({ t: 'base.desk.back', can: false }), { kind: 'back', can: false });
  for (const data of [{ t: 'base.desk.back' }, { t: 'base.desk.back', can: 'yes' }, { t: 'base.desk.back', can: true, url: '/x' }, { t: 'base.desk.backbar', can: true }, null, 'back', []]) assert.equal(back(data), null, JSON.stringify(data));
  assert.equal(back({ t: 'base.desk.back', can: true }, { source: {} }), null);
  assert.equal(back({ t: 'base.desk.back', can: true }, { origin: 'https://evil.example' }), null);
  assert.equal(back({ t: 'base.desk.back', can: true }, {}, 'null'), null);
  assert.equal(ok({ data: { t: 'base.desk.back', can: true }, origin: APP, source: frame }), null);      // a desk that does not ask takes nothing of it
});

test('what a window may ask beside going back: refused only when the manifest is known to have no Dock (decision 1069)', () => {
  const ev = (data) => ({ data, origin: APP, source: frame });
  for (const data of [{ t: 'base.desk.open', url: '/x' }, { t: 'base.desk.title', title: 'x' }, { t: 'base.desk.hello' }, { t: 'base.desk.bar', tools: [] }, { t: 'base.desk.keys', all: true }]) {
    assert.equal(acceptAsk(ev(data), frame, APP, false, 'https://desk.example'), null, data.t);
    assert.ok(acceptAsk(ev(data), frame, APP, true, 'https://desk.example'), data.t + ' with Dock');
    assert.ok(acceptAsk(ev(data), frame, APP, null, 'https://desk.example'), data.t + ' not known yet');
    assert.ok(acceptAsk(ev(data), frame, APP, false, APP), data.t + ' the own server');
  }
  assert.equal(acceptAsk(ev({ t: 'base.desk.back', can: true }), frame, APP, true, APP), null, 'going back has its own door');
});

test('a link of the desk\'s own page into an app of the desk opens that app, anything else is left alone', () => {
  const own = { origin: 'https://desk.example.com', apps: [{ id: 'todo', href: 'https://todo.example.com/' }, { id: 'here', href: 'https://desk.example.com/x' }] };
  assert.deepEqual(appFor('https://todo.example.com/items/7', own), { app: 'todo', url: 'https://todo.example.com/items/7' });
  assert.equal(appFor('https://other.example.com/items/7', own), null);
  assert.equal(appFor('https://desk.example.com/x', own), null);
  assert.equal(appFor('javascript:alert(1)', own), null);
});
