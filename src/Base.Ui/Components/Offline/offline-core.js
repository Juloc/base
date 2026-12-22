// The device side of the offline sets (decision 908): one store, one queue (IndexedDB "base-offline"). A script of a page needs readCopy, queue and takeBack; the rest is the list's and the frame's.
// The store holds the person it belongs to, a random id of this device, the copy of each set, what waits and what was not taken over. It never holds the session's form token: that is asked for when something is
// sent and stays in memory. No word for a person is written here (I18N-01).
const NAME = 'base-offline';
const DAY = 86400000;
const WAIT_DAYS = 28;          // the server remembers a number for 30 days: what waited longer is never sent
const BATCH = 100;
const MOST_WAITING = 500;
const STORES = ['meta', 'copies', 'queue', 'notes'];

const channel = 'BroadcastChannel' in window ? new BroadcastChannel(NAME) : null;
const listeners = new Set();
const state = { offline: !navigator.onLine, signin: false };

/** What the last contact said: { offline, signin }. */
export const status = () => ({ offline: state.offline || !navigator.onLine, signin: state.signin });

/** Calls the function after every change of the store or of the state, also one made in another tab. */
export function onChange(fn) {
  listeners.add(fn);
  return () => listeners.delete(fn);
}

function tell(others) {
  for (const fn of listeners) fn();
  if (others !== false) channel?.postMessage(1);
}
channel?.addEventListener('message', () => tell(false));

/** A random id (UUID version 4); also on an address without https, where the browser gives no randomUUID. */
export function newId() {
  const b = crypto.getRandomValues(new Uint8Array(16));
  b[6] = (b[6] & 0x0f) | 0x40;
  b[8] = (b[8] & 0x3f) | 0x80;
  const x = [...b].map((v) => v.toString(16).padStart(2, '0')).join('');
  return `${x.slice(0, 8)}-${x.slice(8, 12)}-${x.slice(12, 16)}-${x.slice(16, 20)}-${x.slice(20)}`;
}

function open() {
  return new Promise((ok, no) => {
    const r = indexedDB.open(NAME, 1);
    r.addEventListener('upgradeneeded', () => {
      const db = r.result;
      db.createObjectStore('meta', { keyPath: 'key' });
      db.createObjectStore('copies', { keyPath: 'set' });
      db.createObjectStore('queue', { keyPath: 'seq', autoIncrement: true });
      db.createObjectStore('notes', { keyPath: 'seq', autoIncrement: true });
    });
    r.addEventListener('success', () => ok(r.result));
    r.addEventListener('error', () => no(r.error));
  });
}

const got = (request) => new Promise((ok, no) => {
  request.addEventListener('success', () => ok(request.result));
  request.addEventListener('error', () => no(request.error));
});

// one transaction: `work` gets a function that gives a store by name and may await requests of this transaction only
async function tx(mode, work) {
  const db = await open();
  try {
    const t = db.transaction(STORES, mode);
    const done = new Promise((ok, no) => {
      t.addEventListener('complete', ok);
      t.addEventListener('abort', () => no(t.error));
    });
    const result = await work((name) => t.objectStore(name));
    await done;
    return result;
  } finally {
    db.close();
  }
}

const all = (s, name) => got(s(name).getAll());
const owner = () => tx('readonly', (s) => got(s('meta').get('me')));
const pagePerson = () => document.querySelector('b-offline[data-person]')?.dataset.person ?? '';
const declared = () => (document.querySelector('b-offline')?.dataset.sets ?? '').split(',').filter(Boolean);

/** Deletes everything, or with a set what belongs to that set; only while the store belongs to the person of this tab, else nothing. */
export async function wipe(set, person = pagePerson()) {
  await tx('readwrite', async (s) => {
    const me = await got(s('meta').get('me'));
    if (person && me?.person && me.person !== person) return;          // meanwhile it is somebody else's
    if (!set) {
      for (const name of ['copies', 'queue', 'notes']) s(name).clear();
      if (me) s('meta').put({ key: 'me', person: '', device: me.device, lang: me.lang });
      return;
    }
    s('copies').delete(set);
    for (const name of ['queue', 'notes'])
      for (const e of await all(s, name))
        if (e.set === set) s(name).delete(e.seq);
  });
  tell();
}

// the first call of a page makes its person the owner: what belongs to another is gone in the same step
async function take(person) {
  let other = false;
  await tx('readwrite', async (s) => {
    const now = await got(s('meta').get('me'));
    if (now?.person === person) return;
    if (now?.person) {
      for (const name of ['copies', 'queue', 'notes']) s(name).clear();
      other = true;
    }
    s('meta').put({ key: 'me', person, device: now?.device ?? newId(), lang: document.documentElement.lang });
  });
  if (other) tell();
}

// The owner this page may work for, else null. A page claims the store once, when it is new: a page that stayed open while somebody signed out or somebody else signed in does nothing with the store any more.
// A page without a person (the shell, the sign-in) works for whoever the store belongs to.
let claimed = null;
async function claim() {
  const person = pagePerson();
  if (person) await (claimed ??= take(person));
  const me = await owner();
  return me?.person && (!person || me.person === person) ? me : null;
}

// a copy older than its days and an action too old to send go
async function sweep() {
  const now = Date.now();
  await tx('readwrite', async (s) => {
    for (const c of await all(s, 'copies'))
      if (now - c.at > c.days * DAY) s('copies').delete(c.set);
    for (const e of await all(s, 'queue'))
      if (now - Date.parse(e.at) > WAIT_DAYS * DAY) {
        s('queue').delete(e.seq);
        if (!e.sent) s('notes').add({ set: e.set, label: e.label, old: true });
      }
  });
}

/**
 * The copy of a set on this device: { person, rows, at, waiting, notes }, or null when the store has no owner. `rows` is null without a copy. `waiting` are the actions not yet in the rows, in the order they were made,
 * each { id, set, name, input, row, version, mark, at, label, tried, sent }.
 */
export async function readCopy(set) {
  const me = await claim();
  if (!me) return null;
  await sweep();
  return tx('readonly', async (s) => {
    const copy = await got(s('copies').get(set));
    return {
      person: me.person,
      rows: copy?.rows ?? null,
      at: copy?.at ?? 0,
      waiting: (await all(s, 'queue')).filter((e) => e.set === set),
      notes: (await all(s, 'notes')).filter((e) => e.set === set),
    };
  });
}

/** How many actions were not yet taken by the server. */
export async function waitingCount() {
  const me = await owner();
  if (!me?.person) return 0;
  return tx('readonly', async (s) => (await all(s, 'queue')).filter((e) => !e.sent).length);
}

/**
 * Puts an action into the queue and sends it when it can: { name, input, row, version, mark, label }. `input` is the input of the app's service (at most 1 KB as JSON), `label` what the quiet line names when the action is not
 * taken over. Returns its id, or null when nothing was added: the store belongs to another person meanwhile, or 500 actions already wait (a note then says so).
 */
export async function queue(set, action) {
  const me = await claim();
  if (!me) throw new Error('nobody is signed in on this device');
  const input = action.input ?? {};
  if (new TextEncoder().encode(JSON.stringify(input)).length > 1024) throw new RangeError('the input of an action is at most 1 KB');
  const made = newId();
  const id = await tx('readwrite', async (s) => {
    if ((await got(s('meta').get('me')))?.person !== me.person) return null;          // signed out or another person meanwhile
    if ((await all(s, 'queue')).filter((e) => !e.sent).length >= MOST_WAITING) {
      for (const n of await all(s, 'notes'))
        if (n.full && n.set === set) s('notes').delete(n.seq);          // said once
      s('notes').add({ set, label: action.label ?? '', full: true });
      return null;
    }
    s('queue').add({ id: made, set, name: action.name, input, row: action.row ?? null, version: action.version ?? '', mark: action.mark || null, at: new Date().toISOString(), label: action.label ?? '', tried: false, sent: false });
    return made;
  });
  tell();
  sync([set]);
  return id;
}

/** Takes a waiting action out of the queue; false when it was already sent (or may have arrived). */
export async function takeBack(id) {
  const done = await tx('readwrite', async (s) => {
    const e = (await all(s, 'queue')).find((x) => x.id === id);
    if (!e || e.tried || e.sent) return false;
    s('queue').delete(e.seq);
    return true;
  });
  if (done) tell();
  return done;
}

export async function dismiss(seq) {
  await tx('readwrite', (s) => { s('notes').delete(seq); });
  tell();
}

// ---- sending: one tab at a time (Web Locks, else a lease in the store) ----

async function locked(work) {
  if (navigator.locks) return navigator.locks.request(NAME, work);
  const by = newId();
  const mine = await tx('readwrite', async (s) => {
    const l = await got(s('meta').get('lock'));
    if (l && l.until > Date.now()) return false;
    s('meta').put({ key: 'lock', by, until: Date.now() + 60000 });
    return true;
  });
  if (!mine) return null;
  try {
    return await work();
  } finally {
    await tx('readwrite', async (s) => {
      if ((await got(s('meta').get('lock')))?.by === by) s('meta').delete('lock');
    });
  }
}

function setState(change) {
  const before = `${state.offline}${state.signin}`;
  Object.assign(state, change);
  if (before !== `${state.offline}${state.signin}`) tell(false);
}

// an answer of the set's address, or null when there is nothing to go on with; only 410 deletes
async function call(set, me, body) {
  let res;
  try {
    res = await fetch(`/api/offline/${encodeURIComponent(set)}`, {
      method: body ? 'POST' : 'GET',
      credentials: 'same-origin',
      cache: 'no-store',
      headers: { 'X-Base': '1', 'X-Base-Device': me.device, ...(body ? { 'Content-Type': 'application/json' } : {}) },
      body: body ? JSON.stringify(body) : undefined,
      signal: AbortSignal.timeout(20000),
    });
  } catch {
    setState({ offline: true });
    return null;
  }
  setState({ offline: false, signin: res.status === 401 });
  let data = null;
  try {
    data = await res.json();
  } catch {
    return null;          // not our answer (a proxy's page): keep everything
  }
  if (res.status === 410 && data?.error === 'offline.gone') {
    await wipe(data.scope === 'set' ? set : undefined, me.person);
    return null;
  }
  if (res.status === 409 && data?.error === 'offline.other_person') {
    await wipe(undefined, me.person);
    return null;
  }
  return res.ok ? data : null;
}

const pending = async (set) => (await tx('readonly', (s) => all(s, 'queue'))).filter((e) => e.set === set && !e.sent).slice(0, BATCH);

async function change(seqs, patch) {
  await tx('readwrite', async (s) => {
    for (const seq of seqs) {
      const e = await got(s('queue').get(seq));
      if (e) s('queue').put({ ...e, ...patch });
    }
  });
}

async function sendOne(set, me) {
  let view = await call(set, me);
  if (!view) return;
  if (view.person !== me.person) {
    await wipe(undefined, me.person);
    return;
  }
  let sent = false;
  for (;;) {
    const first = await pending(set);
    if (!first.length) break;
    await change(first.map((e) => e.seq), { tried: true });
    const batch = (await pending(set)).filter((e) => e.tried);          // one may have been taken back in between
    if (!batch.length) break;
    const answer = await call(set, me, {
      token: view.token,
      person: me.person,
      actions: batch.map(({ id, name, at, row, version, mark, input }) => ({ id, name, at, row, version, mark, input })),
    });
    if (!answer?.answers?.length) return;
    sent = true;
    const told = new Map(answer.answers.map((a) => [a.id, a]));
    await tx('readwrite', async (s) => {
      for (const e of batch) {
        const a = told.get(e.id);
        const now = a && (await got(s('queue').get(e.seq)));
        if (!now) continue;
        s('queue').put({ ...now, sent: true });
        if (a.state === 'dropped') s('notes').add({ set, label: e.label, why: a.why ?? '' });
      }
    });
    if (told.size < batch.length) break;
  }
  if (sent) view = await call(set, me);
  if (!view || view.person !== me.person) return;
  // the fresh rows hold what was sent: both change in one step, so nothing flickers back
  await tx('readwrite', async (s) => {
    if ((await got(s('meta').get('me')))?.person !== me.person) return;          // signed out meanwhile
    s('copies').put({ set, rows: view.rows, at: Date.now(), days: view.days });
    for (const e of await all(s, 'queue'))
      if (e.set === set && e.sent) s('queue').delete(e.seq);
    s('meta').put({ key: 'me', person: me.person, device: me.device, lang: view.lang });
  });
  tell();
}

let next = null;
const wanted = new Set();

/** Sends what waits and fetches the rows again, for the sets of this device and the given ones. Calls that come while one waits join it. */
export function sync(sets = []) {
  for (const set of sets) wanted.add(set);
  next ??= (async () => {
    await null;
    try {
      await locked(async () => {
        next = null;          // what is asked from now on runs after this round
        const me = await claim();
        if (!me) return;
        await sweep();
        const here = declared();
        const known = await tx('readonly', async (s) => [...(await all(s, 'copies')).map((c) => c.set), ...(await all(s, 'queue')).map((e) => e.set)]);
        const round = new Set([...known, ...wanted]);
        wanted.clear();
        for (const set of round) {
          if (here.includes(set)) await sendOne(set, me);
          else if (here.length && known.includes(set)) await wipe(set, me.person);          // the app no longer declares it
        }
      });
    } finally {
      next = null;
      tell(false);
    }
  })().catch(() => {});
  return next;
}
