// The ready list of an offline set (decision 908). The server wrote the rows; with the script a tick or a new line goes into the queue on the device, and the rows are written from the copy and what waits.
// In the shell (no network) they are written from the copy alone. Every row is a copy of the server's empty row (<template>), every text goes in as text, every word comes from the element's data- attributes.
import { readCopy, queue, sync, onChange, dismiss, status } from './offline-core.js';

// what waits, laid over the rows: a tick sets the state, an add puts a row whose id is the action's (the app's service gives the new row that id)
function laid(rows, waiting, names) {
  const out = rows.map((r) => ({ ...r }));
  for (const e of waiting) {
    if (e.name === names.tick) {
      const row = out.find((r) => r.id === e.row);
      if (row) row.done = e.input.done === true;
    } else if (e.name === names.add && !out.some((r) => r.id === e.id)) {
      out.push({ id: e.id, text: String(e.input.text ?? ''), done: false, version: '' });
    }
  }
  return out.filter((r) => !r.dueFrom || Date.parse(r.dueFrom) <= Date.now());
}

class OfflineList extends HTMLElement {
  connectedCallback() {
    const set = this.dataset.set;
    // only a set the frame declares: a list shown elsewhere (the catalogue) stays as the server wrote it
    this.on = (document.querySelector('b-offline')?.dataset.sets ?? '').split(',').includes(set);
    if (!this.on) return;
    this.stop = new AbortController();
    this.addEventListener('submit', (e) => this.send(e), { signal: this.stop.signal });
    this.addEventListener('click', (e) => this.forget(e), { signal: this.stop.signal });
    window.addEventListener('offline', () => this.draw(), { signal: this.stop.signal });
    this.off = onChange(() => this.draw());
    this.draw();
    sync([set]);
  }

  disconnectedCallback() {
    this.stop?.abort();
    this.off?.();
  }

  get names() {
    return { tick: this.dataset.tick, add: this.dataset.add };
  }

  send(event) {
    const form = event.target;
    const data = new FormData(form);
    const act = data.get('act');
    let action = null;
    if (act && act === this.names.tick) {
      const done = data.get('done') === 'true';
      const label = form.closest('[data-row]')?.querySelector('[data-title]')?.textContent ?? '';
      action = { name: act, row: data.get('row'), version: data.get('version'), mark: data.get('mark'), input: { done }, label };
    } else if (act && act === this.names.add) {
      const text = String(data.get('text') ?? '').trim();
      if (text) action = { name: act, input: { text }, label: text };
    } else {
      return;
    }
    event.preventDefault();
    if (!action) return;
    queue(this.dataset.set, action).then(
      (id) => { if (id && act === this.names.add) form.reset(); },          // nothing added: the line stays in the field
      () => form.submit());          // no store on this browser: the form goes as it is
  }

  forget(event) {
    const button = event.target.closest('[data-dismiss]');
    if (button) dismiss(Number(button.closest('li').dataset.note));
  }

  async draw() {
    const turn = (this.turn = (this.turn ?? 0) + 1);
    let copy = null;
    try {
      copy = await readCopy(this.dataset.set);
    } catch {
      return;
    }
    if (turn !== this.turn) return;          // a later call draws
    const shell = 'shell' in this.dataset;
    this.line(copy);
    this.notes(copy);
    if (!copy?.rows) {
      if (shell || this.drawn) this.rows([], true);
      return;
    }
    // online, what the server has just written is newer than a copy from before this page, unless something waits
    if (!shell && !this.drawn && !copy.waiting.length && copy.at < performance.timeOrigin) return;
    this.rows(laid(copy.rows, copy.waiting, this.names), false);
  }

  line(copy) {
    const { offline, signin } = status();
    const waiting = copy ? copy.waiting.filter((e) => !e.sent).length : 0;
    const words = [];
    if (offline) words.push(this.dataset.wOff);
    else if (signin) words.push(this.dataset.wSignin);
    if (waiting) words.push(this.dataset.wWaiting.replace('{n}', String(waiting)));
    const line = this.querySelector('.offline-line');
    line.textContent = words.join(' · ');
    line.hidden = !words.length;
    this.querySelector('.offline-signin').hidden = !(signin && !offline);
  }

  notes(copy) {
    const list = this.querySelector('[data-notes]');
    const template = this.querySelector('template[data-tpl="note"]');
    const items = (copy?.notes ?? []).map((note) => {
      const item = template.content.firstElementChild.cloneNode(true);
      item.dataset.note = note.seq;
      item.querySelector('span').textContent = this.dataset.wDropped
        .replace('{what}', () => note.label)
        .replace('{why}', () => (note.old ? this.dataset.wOld : note.full ? this.dataset.wFull : note.why));
      return item;
    });
    list.replaceChildren(...items);
    list.hidden = !items.length;
  }

  rows(rows, none) {
    // the same rows as shown: nothing is replaced, so a row under a finger and the focus stay where they are
    const key = `${none} ${JSON.stringify(rows)}`;
    if (key === this.key) return;
    this.key = key;
    const list = this.querySelector('[data-rows]');
    const focused = this.contains(document.activeElement) ? document.activeElement.closest('[data-row]')?.dataset.row : null;
    const nodes = [];
    const groups = new Map();
    const grouped = rows.some((r) => r.group);
    for (const row of rows) {
      const node = this.row(row);
      if (!grouped) {
        nodes.push(node);
        continue;
      }
      const name = row.group ?? '';
      if (!groups.has(name)) {
        const group = this.querySelector('template[data-tpl="group"]').content.firstElementChild.cloneNode(true);
        group.querySelector('.grp-title').textContent = name;
        groups.set(name, group.querySelector('.grp-rows'));
        nodes.push(group);
      }
      groups.get(name).append(node);
    }
    list.replaceChildren(...nodes);
    this.drawn = true;
    const empty = this.querySelector('.offline-empty');
    this.empty ??= empty.textContent;
    empty.textContent = none ? this.dataset.wNothing : this.empty;
    empty.hidden = rows.length > 0;
    if (focused) [...list.querySelectorAll('[data-row]')].find((n) => n.dataset.row === focused)?.querySelector('button')?.focus();
  }

  row(row) {
    const node = this.querySelector('template[data-tpl="row"]').content.firstElementChild.cloneNode(true);
    node.dataset.row = row.id;
    node.dataset.version = row.version ?? '';
    node.querySelector('.row').classList.toggle('ticked', !!row.done);
    node.querySelector('[data-title]').textContent = row.text;
    const sub = node.querySelector('.rm');
    sub.textContent = row.sub ?? '';
    sub.hidden = !row.sub;
    const form = node.querySelector('form');
    if (form) {
      form.querySelector('[name="row"]').value = row.id;
      form.querySelector('[name="version"]').value = row.version ?? '';
      form.querySelector('[name="mark"]').value = row.mark ?? '';
      form.querySelector('[name="done"]').value = row.done ? 'false' : 'true';
      const button = form.querySelector('button');
      const words = (row.done ? this.dataset.wUntick : this.dataset.wTick).replace('{title}', () => row.text);
      button.classList.toggle('done', !!row.done);
      button.setAttribute('aria-pressed', row.done ? 'true' : 'false');
      button.setAttribute('aria-label', words);
      button.setAttribute('title', words);
    }
    return node;
  }
}

customElements.define('b-offlinelist', OfflineList);
