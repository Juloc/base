// <b-pick>: the field "choose a file" of a form (FilePick.Field) and <b-pickdlg>: the one dialog behind its button (CODE-06: plain modules, no library). Without script the field is a plain <input type="file"> and
// this file does nothing. With script the button (a link of the dialog host, DialogHost.js, which fetches the card of the own server and shows it) opens the dialog, the person ticks files from the sources, and "Attach" hands them to the field: files of
// the device go into the real input (so the form posts them as it always does), a file of Files or Drive becomes a hidden input `{name}.pick` with its ticket or its id, and each is a chip with a cross.
// The words come from data- attributes the server wrote (I18N-01); nothing here sends a byte of a file anywhere.
import { h, icon, word } from './dom.js';
import { pickValue, fits, acceptMessage } from './FilePickRules.js';

const sizeText = (el, n) => {
  const one = (key, v) => word(el, key).replace('{n}', v);
  if (n < 1024) return one('sizeB', String(n));
  if (n < 1048576) return one('sizeK', String(Math.round(n / 1024)));
  return one('sizeM', (n / 1048576).toFixed(1));
};

const keyOf = (e) => (e.kind === 'dev' ? `dev:${e.file.name}:${e.file.size}:${e.file.lastModified}` : `${e.kind}:${e.id}`);

class BPick extends HTMLElement {
  #input = null;
  #list = null;
  #entries = [];

  connectedCallback() {
    this.#input = this.querySelector('input[type="file"]');
    this.#list = this.querySelector('.pick-chips');
    if (!this.#input || !this.#list) return;
    // files the plain input already holds (the script came late) start the list
    this.#entries = [...this.#input.files].map((file) => ({ kind: 'dev', file }));
    this.#paint();
  }

  get multiple() { return this.hasAttribute('data-multiple'); }

  /** What the dialog hands over: files of the device ({kind:'dev', file}) and picks ({kind:'files'|'drive', id, name, size}). A field that takes one file keeps the last. */
  attach(items) {
    const kept = this.multiple ? this.#entries : [];
    const known = new Set(kept.map(keyOf));
    const fresh = items.filter((i) => !known.has(keyOf(i)));
    this.#entries = this.multiple ? [...kept, ...fresh] : fresh.slice(-1);
    this.#sync();
    this.#paint();
  }

  #sync() {
    const transfer = new DataTransfer();
    for (const e of this.#entries) if (e.kind === 'dev') transfer.items.add(e.file);
    this.#input.files = transfer.files;
    for (const old of this.querySelectorAll('input.pick-hidden')) old.remove();
    for (const e of this.#entries) {
      const value = e.kind === 'dev' ? null : pickValue(e.kind, e.id);
      if (value) this.append(h('input', { type: 'hidden', class: 'pick-hidden', name: this.dataset.name + '.pick', value }));
    }
  }

  #paint() {
    this.#list.hidden = this.#entries.length === 0;
    this.#list.replaceChildren(...this.#entries.map((e, i) => {
      const name = e.kind === 'dev' ? e.file.name : e.name;
      const label = word(this, 'remove').replace('{name}', name);
      const x = h('button', { class: 'chip-x', type: 'button', 'aria-label': label, title: label }, icon(this, 'x'));
      x.addEventListener('click', () => { this.#entries.splice(i, 1); this.#sync(); this.#paint(); this.querySelector('.pick-open')?.focus(); });
      return h('li', { class: 'chip on list-bar-chip' }, h('span', { text: name }), x);
    }));
  }
}

// the dialog is the one of the dialog host (DialogHost.js, DIALOG-01): this closes the one an element of the card is in
const closeDialog = (el) => el.closest('dialog')?.close();

class BPickDlg extends HTMLElement {
  #field = null;
  #dev = [];          // {file, on}
  #go = null;
  #foot = null;
  #frame = null;
  #origin = '';
  #popup = null;
  #drive = new Map();         // id -> {id, name, size}: ticked in Google Drive, over every folder
  #path = [];                 // the folders stepped into: [{id, name}], the top is {id: 'root'}
  #more = '';                 // the cursor of the next page of the folder
  #driveOn = false;
  #channel = null;

  connectedCallback() {
    const dialog = this.closest('dialog');
    this.#field = document.getElementById(this.dataset.field || '');
    if (!dialog || !this.#field || typeof this.#field.attach !== 'function') return;
    this.#go = dialog.querySelector('[data-pick-go]');
    this.#foot = dialog.querySelector('.sheet-foot');
    this.#go?.addEventListener('click', () => this.#attach());
    for (const x of dialog.querySelectorAll('[data-pick-cancel]')) x.addEventListener('click', () => closeDialog(this));      // the cross of the head is closed by the dialog host
    for (const radio of this.querySelectorAll('input[name="pick-src"]')) radio.addEventListener('change', () => this.#show(radio.value));
    this.#devPane();
    this.#filesPane();
    this.#drivePane();
    this.#show(this.querySelector('input[name="pick-src"]:checked')?.value || 'dev');
  }

  disconnectedCallback() {
    window.removeEventListener('message', this.#onMessage);
    window.removeEventListener('focus', this.#onFocus);
    this.#channel?.close();
    if (this.#popup && !this.#popup.closed) this.#popup.close();
  }

  get #accept() { return this.dataset.accept || ''; }
  get #multiple() { return this.hasAttribute('data-multiple'); }

  #show(src) {
    for (const pane of this.querySelectorAll('[data-pane]')) pane.hidden = pane.dataset.pane !== src;
    // the Files app has its own "Attach" and "Cancel" inside its page: the foot of this dialog is not shown over it
    if (this.#foot) this.#foot.hidden = src === 'files';
    if (src === 'files') this.#openFrame();
    if (src === 'drive') this.#openDrive();
    this.#count();
  }

  // ---- the Files app: its page in a frame, and the messages it sends back (SEC-05: only from its origin AND from the window this dialog opened) ----
  #filesPane() {
    const pane = this.querySelector('[data-pane="files"]');
    this.#frame = pane?.querySelector('iframe') || null;
    if (!pane || !this.#frame) return;
    this.#origin = pane.dataset.origin || '';
    window.addEventListener('message', this.#onMessage);
    pane.querySelector('.pick-popup')?.addEventListener('click', () => {
      const url = this.#filesUrl();
      if (url) this.#popup = window.open(url, 'base-files-pick', 'popup=yes,width=980,height=720');
    });
  }

  /** The address of the Files page, only when it is on the origin the server named. */
  #filesUrl() {
    const pane = this.querySelector('[data-pane="files"]');
    try {
      const url = new URL(pane?.dataset.src || '');
      return url.origin === this.#origin && (url.protocol === 'https:' || url.protocol === 'http:') ? url.href : '';
    } catch { return ''; }
  }

  #openFrame() {
    if (!this.#frame || this.#frame.getAttribute('src')) return;
    const url = this.#filesUrl();
    if (url) this.#frame.setAttribute('src', url);
  }

  #onMessage = (event) => {
    const message = acceptMessage(event, this.#origin, this.#frame?.contentWindow, this.#popup);
    if (!message) return;
    if (message.type === 'pick') this.#field.attach(message.files.map((f) => ({ kind: 'files', id: f.ticket, name: f.name, size: f.size })));
    if (message.type === 'pick' || message.type === 'cancel') {
      if (this.#popup && !this.#popup.closed) this.#popup.close();
      closeDialog(this);
    }
  };

  // ---- this device: a drop field, the chooser of the browser (on a phone: the camera, the photos or the files), and the files as rows with a check box ----
  #devPane() {
    const pane = this.querySelector('[data-pane="dev"]');
    const input = pane?.querySelector('input[type="file"]');
    if (!pane || !input) return;
    const drop = pane.querySelector('.pick-drop');
    pane.querySelector('.pick-choose')?.addEventListener('click', () => input.click());
    input.addEventListener('change', () => { this.#take([...input.files]); input.value = ''; });
    let depth = 0;
    drop.addEventListener('dragenter', (e) => { e.preventDefault(); depth++; drop.classList.add('over'); });
    drop.addEventListener('dragover', (e) => { e.preventDefault(); if (e.dataTransfer) e.dataTransfer.dropEffect = 'copy'; });
    drop.addEventListener('dragleave', () => { if (--depth <= 0) { depth = 0; drop.classList.remove('over'); } });
    drop.addEventListener('drop', (e) => { e.preventDefault(); depth = 0; drop.classList.remove('over'); if (e.dataTransfer?.files.length) this.#take([...e.dataTransfer.files]); });
  }

  #take(files) {
    const fine = files.filter((f) => fits(f, this.#accept));
    const note = this.querySelector('.pick-error');
    const first = files.find((f) => !fits(f, this.#accept));
    if (note) { note.hidden = !first; const span = note.querySelector('span'); if (span) span.textContent = first ? word(this, 'refused').replace('{name}', first.name) : ''; }
    if (!this.#multiple && fine.length) this.#dev = [];
    for (const file of this.#multiple ? fine : fine.slice(-1)) {
      if (!this.#dev.some((d) => d.file.name === file.name && d.file.size === file.size && d.file.lastModified === file.lastModified)) this.#dev.push({ file, on: true });
    }
    this.#paintDev();
    this.#count();
  }

  #row(name, meta, on, toggle) {
    const box = h('input', { class: 't-check', type: 'checkbox', 'aria-label': word(this, 'choose').replace('{name}', name) });
    box.checked = on;
    box.addEventListener('change', () => toggle(box.checked));
    return h('li', null, h('label', { class: 'row wrap' }, h('span', { class: 'dot' }, icon(this, 'file')), h('div', { class: 'g' }, h('span', { class: 'rn', text: name }), h('span', { class: 'rm', text: meta })), box));
  }

  #paintDev() {
    const list = this.querySelector('[data-pane="dev"] .pick-list');
    list.hidden = this.#dev.length === 0;
    list.replaceChildren(...this.#dev.map((d) => this.#row(d.file.name, sizeText(this, d.file.size), d.on, (on) => {
      if (on && !this.#multiple) { for (const o of this.#dev) o.on = false; this.#drive.clear(); this.#reloadDriveRows(); }
      d.on = on;
      this.#paintDev();
      this.#count();
    })));
  }

  // ---- Google Drive: the folders and files come from the own server (never from Google in this page); a person without a connection is asked to connect in a window of its own ----
  #drivePane() {
    const pane = this.querySelector('[data-pane="drive"]');
    if (!pane) return;
    this.#driveOn = true;
    pane.querySelector('.pick-more')?.addEventListener('click', () => this.#loadDrive(this.#path[this.#path.length - 1].id, this.#more, true));
    // the window that finished the connect says so; a browser without BroadcastChannel is caught when this window gets the focus back
    if ('BroadcastChannel' in window) {
      this.#channel = new BroadcastChannel('base-pick-drive');
      this.#channel.addEventListener('message', () => this.#reloadDrive());
    }
    window.addEventListener('focus', this.#onFocus);
    pane.querySelector('.pick-connect-go')?.addEventListener('click', (e) => this.#connect(e.currentTarget));
  }

  // "Connect Google": a form of its own OUTSIDE the card (the dialog host sends the forms of its card by fetch), posted to a window of its own; the page Google sends back closes it and tells this dialog
  #connect(button) {
    const form = h('form', { method: 'post', action: button.dataset.post, target: '_blank', hidden: true }, h('input', { type: 'hidden', name: '_token', value: button.dataset.token || '' }));
    document.body.append(form);
    form.submit();
    form.remove();
  }

  #onFocus = () => {
    const pane = this.querySelector('[data-pane="drive"]');
    if (pane && !pane.hidden && !pane.querySelector('.pick-connect').hidden) this.#reloadDrive();
  };

  #openDrive() {
    if (!this.#driveOn || this.#path.length) return;
    const pane = this.querySelector('[data-pane="drive"]');
    this.#path = [{ id: 'root', name: word(pane, 'root') }];
    this.#loadDrive('root', '', false);
  }

  #reloadDrive() {
    if (!this.#driveOn || !this.#path.length) return;
    this.#loadDrive(this.#path[this.#path.length - 1].id, '', false);
  }

  async #loadDrive(folder, cursor, append) {
    const pane = this.querySelector('[data-pane="drive"]');
    const list = pane.querySelector('.pick-drive-list');
    const say = (text) => { const note = pane.querySelector('.pick-drive-error'); note.hidden = !text; note.querySelector('span').textContent = text; };
    say('');
    try {
      const r = await fetch(`${pane.dataset.url}?folder=${encodeURIComponent(folder)}${cursor ? `&cursor=${encodeURIComponent(cursor)}` : ''}`, { credentials: 'same-origin', headers: { 'X-Base': '1', Accept: 'application/json' } });
      const answer = await r.json().catch(() => ({}));
      const connect = pane.querySelector('.pick-connect');
      if (answer.connect) { connect.hidden = false; list.hidden = true; pane.querySelector('.pick-crumbs').hidden = true; pane.querySelector('.pick-more').hidden = true; return; }
      if (!r.ok || !Array.isArray(answer.folders) || !Array.isArray(answer.files)) { say(word(pane, 'driveFailed')); return; }
      connect.hidden = true;
      this.#more = typeof answer.next === 'string' ? answer.next : '';
      const rows = [
        ...answer.folders.map((f) => this.#dir(f)),
        ...answer.files.map((f) => this.#row(f.name, sizeText(this, f.size || 0), this.#drive.has(f.id), (on) => this.#tick({ id: f.id, name: f.name, size: f.size || 0 }, on))),
      ];
      list.replaceChildren(...(append ? [...list.children, ...rows] : rows));
      list.hidden = list.children.length === 0;
      pane.querySelector('.pick-drive-empty').hidden = list.children.length > 0;
      pane.querySelector('.pick-more').hidden = !this.#more;
      this.#crumbs(pane);
    } catch { say(word(pane, 'driveFailed')); }
  }

  #dir(folder) {
    const a = h('a', { class: 'row wrap', href: '#' }, h('span', { class: 'dot f' }, icon(this, 'folder')), h('div', { class: 'g' }, h('span', { class: 'rn', text: folder.name })), icon(this, 'right'));
    a.addEventListener('click', (e) => { e.preventDefault(); this.#path.push({ id: folder.id, name: folder.name }); this.#loadDrive(folder.id, '', false); });
    return h('li', null, a);
  }

  #crumbs(pane) {
    const nav = pane.querySelector('.pick-crumbs');
    nav.hidden = this.#path.length < 2;
    nav.replaceChildren(...this.#path.map((p, i) => {
      const last = i === this.#path.length - 1;
      const chip = h('button', { class: last ? 'chip on' : 'chip', type: 'button', text: p.name, 'aria-current': last ? 'true' : null });
      chip.addEventListener('click', () => { if (last) return; this.#path.length = i + 1; this.#loadDrive(p.id, '', false); });
      return chip;
    }));
  }

  // the rows of the folder on show take their boxes from what is ticked (a single choice cleared them)
  #reloadDriveRows() {
    for (const li of this.querySelectorAll('.pick-drive-list .t-check')) li.checked = false;
  }

  #tick(file, on) {
    if (on && !this.#multiple) { this.#drive.clear(); for (const d of this.#dev) d.on = false; this.#paintDev(); }
    if (on) this.#drive.set(file.id, file); else this.#drive.delete(file.id);
    this.#count();
  }

  // ---- what is ticked, over every source ----
  #items() { return [...this.#dev.filter((d) => d.on).map((d) => ({ kind: 'dev', file: d.file })), ...[...this.#drive.values()].map((f) => ({ kind: 'drive', id: f.id, name: f.name, size: f.size }))]; }

  #count() {
    if (!this.#go) return;
    const n = this.#items().length;
    this.#go.disabled = n === 0;
    const label = this.#go.querySelector('.pick-go-n');
    if (label) label.textContent = n > 0 ? ` (${n})` : '';
  }

  #attach() {
    const items = this.#items();
    if (!items.length) return;
    this.#field.attach(items);
    closeDialog(this);
  }
}

// ---- "Save in Files": the dialog holds the Files app's save page; its message brings the slot, the own server puts the bytes there ----
const TOAST_MS = 8000;

/** The toast of the base (the .toast of Toast.cs): a line on a dark card with one link, in the region the page may already have. */
function toast(words, link) {
  let region = document.querySelector('.toasts');
  if (!region) { region = h('div', { class: 'toasts', 'aria-live': 'polite' }); document.body.append(region); }
  const t = h('div', { class: 'toast ok has-action', role: 'status' }, h('span', { class: 'toast-text', text: words.saved }),
    link ? h('a', { class: 'btn link toast-action', href: link, text: words.open }) : null);
  region.append(t);
  setTimeout(() => t.remove(), TOAST_MS);
}

class BPickSave extends HTMLElement {
  #frame = null;
  #popup = null;
  #busy = false;

  connectedCallback() {
    const dialog = this.closest('dialog');
    this.#frame = this.querySelector('iframe');
    if (!dialog || !this.#frame) return;
    dialog.querySelector('.sheet-foot')?.setAttribute('hidden', '');      // the Files app has its own "Save here" and "Cancel"
    const url = this.#url();
    if (url) this.#frame.setAttribute('src', url);
    window.addEventListener('message', this.#onMessage);
    this.querySelector('.pick-popup')?.addEventListener('click', () => { if (url) this.#popup = window.open(url, 'base-files-save', 'popup=yes,width=980,height=720'); });
  }

  disconnectedCallback() {
    window.removeEventListener('message', this.#onMessage);
    if (this.#popup && !this.#popup.closed) this.#popup.close();
  }

  #url() {
    try {
      const url = new URL(this.dataset.src || '');
      return url.origin === this.dataset.origin && (url.protocol === 'https:' || url.protocol === 'http:') ? url.href : '';
    } catch { return ''; }
  }

  #say(text) {
    const note = this.querySelector('.pick-error');
    if (!note) return;
    note.hidden = !text;
    const span = note.querySelector('span');
    if (span) span.textContent = text;
  }

  #onMessage = async (event) => {
    const message = acceptMessage(event, this.dataset.origin || '', this.#frame?.contentWindow, this.#popup);
    if (!message) return;
    if (message.type === 'cancel') { closeDialog(this); return; }
    if (message.type !== 'save' || this.#busy) return;
    this.#busy = true;
    const words = { saved: word(this, 'saved'), open: word(this, 'open') };
    const origin = this.dataset.origin;
    try {
      const body = new URLSearchParams({ _token: this.dataset.token || '', ref: this.dataset.ref || '', slot: message.slot });
      const r = await fetch(this.dataset.post, { method: 'POST', credentials: 'same-origin', headers: { 'X-Base': '1', Accept: 'application/json' }, body });
      const answer = await r.json().catch(() => ({}));
      if (r.ok && answer.ok) {
        // the link only when it is an address on the origin of the Files app
        let link = '';
        try { const u = new URL(answer.link || ''); if (u.origin === origin) link = u.href; } catch { /* none */ }
        closeDialog(this);
        toast(words, link);
        return;
      }
      this.#say(answer.code === 'gone' ? word(this, 'gone') : answer.code === 'too_large' ? word(this, 'tooLarge') : word(this, 'failed'));
    } catch { this.#say(word(this, 'failed')); }
    this.#busy = false;
  };
}

// the page after Google: it tells the dialog that waits (another window of this origin) and closes the window it was opened in
class BPickDone extends HTMLElement {
  connectedCallback() {
    if (this.dataset.state !== 'done') return;
    try { const channel = new BroadcastChannel('base-pick-drive'); channel.postMessage('connected'); channel.close(); } catch { /* the dialog is caught when its window gets the focus back */ }
    if (window.opener) setTimeout(() => window.close(), 400);
  }
}

customElements.define('b-pickdone', BPickDone);
customElements.define('b-pick', BPick);
customElements.define('b-picksave', BPickSave);
customElements.define('b-pickdlg', BPickDlg);
