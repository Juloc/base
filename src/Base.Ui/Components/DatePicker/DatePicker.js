// <b-date>: the date picker of the base over a real <input type="date"> (CODE-06). The input stays the form's value (ISO, yyyy-mm-dd, under its own name) and works alone; with script it becomes a hidden field
// and a button in the look of a field shows the day in the language of the PAGE (<html lang>, never the browser's: de 19.12.2026, en 19 Dec 2026) with a calendar icon. The button opens a month calendar (a popover
// on a wide screen, a sheet from below on a phone). Keyboard in the calendar: arrows move by a day or a week, Page keys by a month, Home and End to the ends of the week, Enter or Space chooses, Escape closes and
// the focus goes back to the button. The words (previous, next, clear, empty) come from data- attributes written by the server; names of months and days come from Intl in the page's language.
import { h, icon, nextId, word } from './dom.js';

const pad = (n) => String(n).padStart(2, '0');
const isWide = () => matchMedia('(min-width: 600px)').matches;
const NUMERIC = ['de'];                       // languages that write a day as 19.12.2026; every other language writes the month as a short name (19 Dec 2026)

const parse = (text) => {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text || '');
  if (!m) return null;
  const date = new Date(Date.UTC(+m[1], +m[2] - 1, +m[3]));
  return date.getUTCFullYear() === +m[1] && date.getUTCMonth() === +m[2] - 1 && date.getUTCDate() === +m[3] ? date : null;
};
const toIso = (date) => `${date.getUTCFullYear()}-${pad(date.getUTCMonth() + 1)}-${pad(date.getUTCDate())}`;
const addDays = (date, n) => new Date(date.getTime() + n * 86400000);
const addMonths = (date, n) => {              // the same day of another month, or its last day when that month is shorter
  const first = new Date(Date.UTC(date.getUTCFullYear(), date.getUTCMonth() + n, 1));
  const last = new Date(Date.UTC(first.getUTCFullYear(), first.getUTCMonth() + 1, 0)).getUTCDate();
  return new Date(Date.UTC(first.getUTCFullYear(), first.getUTCMonth(), Math.min(date.getUTCDate(), last)));
};
const today = () => { const now = new Date(); return new Date(Date.UTC(now.getFullYear(), now.getMonth(), now.getDate())); };

const language = () => (document.documentElement.lang || 'en').trim() || 'en';
const formatter = (options) => {
  const lang = language(), tag = lang.toLowerCase() === 'en' ? 'en-GB' : lang;
  try { return new Intl.DateTimeFormat(tag, { ...options, timeZone: 'UTC' }); } catch { return new Intl.DateTimeFormat('en-GB', { ...options, timeZone: 'UTC' }); }
};
const dayFormat = () => formatter(NUMERIC.includes(language().slice(0, 2).toLowerCase()) ? { day: '2-digit', month: '2-digit', year: 'numeric' } : { day: 'numeric', month: 'short', year: 'numeric' });

class BDate extends HTMLElement {
  #input = null;
  #button = null;
  #valueEl = null;
  #ui = null;          // the open calendar and what belongs to it, or null
  #view = null;        // the first day of the month shown
  #focus = null;       // the day that holds the focus in the grid

  connectedCallback() {
    if (this.#button) return;
    const input = this.querySelector('input');
    if (!input) return;
    this.#input = input;
    const id = input.id || nextId('bd');
    this.#valueEl = h('span', { class: 'bd-value' });
    // the button takes the input's id, so the label of the field names it; the input stays in the form as a hidden field with the ISO value and the name
    this.#button = h('button', {
      class: 'input bd-button', type: 'button', id, 'aria-haspopup': 'dialog', 'aria-expanded': 'false',
      'aria-describedby': input.getAttribute('aria-describedby'), 'aria-invalid': input.getAttribute('aria-invalid'), disabled: input.disabled,
    }, this.#valueEl, icon(this, 'calendar'));
    input.removeAttribute('id');
    input.type = 'hidden';
    this.append(this.#button);
    this.#button.addEventListener('click', () => (this.#ui ? this.#close(true) : this.#show()));
    this.#button.addEventListener('keydown', (e) => { if (e.key === 'ArrowDown' && !this.#ui) { e.preventDefault(); this.#show(); } });
    input.addEventListener('change', () => this.#paint());
    this.#paint();
    if (input.autofocus) this.#button.focus();
  }

  disconnectedCallback() { this.#close(false); }

  #paint() {
    const date = parse(this.#input.value);
    this.#valueEl.textContent = date ? dayFormat().format(date) : word(this, 'empty');
    this.#valueEl.classList.toggle('none', !date);
  }

  #set(date) {
    this.#input.value = date ? toIso(date) : '';
    this.#paint();
    this.#input.dispatchEvent(new Event('input', { bubbles: true }));
    this.#input.dispatchEvent(new Event('change', { bubbles: true }));
  }

  #place() {
    if (!this.#ui) return;
    const pop = this.#ui.pop;
    if (!isWide()) { pop.style.left = pop.style.top = pop.style.width = ''; pop.style.bottom = ''; return; }   // the sheet: the stylesheet places it
    const r = this.#button.getBoundingClientRect(), gap = 8, margin = 8;
    const width = Math.min(Math.max(r.width, 300), innerWidth - margin * 2);
    pop.style.width = width + 'px';
    pop.style.left = Math.max(margin, Math.min(r.left, innerWidth - width - margin)) + 'px';
    pop.style.top = '0'; pop.style.bottom = '';
    const need = pop.offsetHeight, below = innerHeight - r.bottom - gap - margin, above = r.top - gap - margin;
    if (need <= below || below >= above) pop.style.top = r.bottom + gap + 'px';
    else { pop.style.top = 'auto'; pop.style.bottom = innerHeight - r.top + gap + 'px'; }
  }

  #render() {
    const { title, body } = this.#ui, view = this.#view, chosen = parse(this.#input.value), now = today();
    title.textContent = formatter({ month: 'long', year: 'numeric' }).format(view);
    const lead = (view.getUTCDay() + 6) % 7;                        // the week starts on Monday, as the base's month grid does
    const start = addDays(view, -lead);
    const weekday = formatter({ weekday: 'short' });
    const head = h('tr', {}, [0, 1, 2, 3, 4, 5, 6].map((i) => h('th', { scope: 'col', text: weekday.format(addDays(new Date(Date.UTC(2024, 0, 1)), i)) })));
    const last = new Date(Date.UTC(view.getUTCFullYear(), view.getUTCMonth() + 1, 0)).getUTCDate();
    const weeks = Math.ceil((lead + last) / 7), focusIso = toIso(this.#focus);
    const rows = [], min = this.#input.getAttribute('min'), max = this.#input.getAttribute('max');
    for (let w = 0; w < weeks; w++) {
      const cells = [];
      for (let i = 0; i < 7; i++) {
        const day = addDays(start, w * 7 + i), iso = toIso(day), inMonth = day.getUTCMonth() === view.getUTCMonth();
        const isChosen = chosen && toIso(chosen) === iso, isToday = toIso(now) === iso;
        const label = dayFormat().format(day), off = !!((min && iso < min) || (max && iso > max));       // min and max of the input (ISO text compares like dates)
        const button = h('button', {
          class: 'mg-day', type: 'button', 'data-iso': iso, tabindex: iso === focusIso ? '0' : '-1', 'aria-label': label,
          'aria-pressed': isChosen ? 'true' : 'false', 'aria-current': isToday ? 'date' : null, disabled: off,
        }, h('span', { class: 'mg-num', text: String(day.getUTCDate()) }));
        cells.push(h('td', { class: 'mg-cell' + (inMonth ? '' : ' out') + (isToday ? ' today' : '') + (isChosen ? ' sel' : '') }, button));
      }
      rows.push(h('tr', {}, cells));
    }
    body.replaceChildren(h('table', { class: 'mgrid pick', 'aria-label': title.textContent }, h('thead', {}, head), h('tbody', {}, rows)));
  }

  #moveFocus(date) {
    this.#focus = date;
    if (date.getUTCMonth() !== this.#view.getUTCMonth() || date.getUTCFullYear() !== this.#view.getUTCFullYear()) this.#view = new Date(Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), 1));
    this.#render();
    this.#ui.body.querySelector(`[data-iso="${toIso(date)}"]`)?.focus();
  }

  #step(months) {
    const next = addMonths(this.#focus, months);
    this.#moveFocus(next);
  }

  #onKey(e) {
    const keys = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -7, ArrowDown: 7 };
    if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); this.#close(true); return; }
    if (e.key === 'Tab') { this.#close(true); return; }
    if (!e.target.closest('.mg-day')) return;
    if (e.key in keys) { e.preventDefault(); this.#moveFocus(addDays(this.#focus, keys[e.key])); }
    else if (e.key === 'PageDown') { e.preventDefault(); this.#step(e.shiftKey ? 12 : 1); }
    else if (e.key === 'PageUp') { e.preventDefault(); this.#step(e.shiftKey ? -12 : -1); }
    else if (e.key === 'Home') { e.preventDefault(); this.#moveFocus(addDays(this.#focus, -((this.#focus.getUTCDay() + 6) % 7))); }
    else if (e.key === 'End') { e.preventDefault(); this.#moveFocus(addDays(this.#focus, 6 - ((this.#focus.getUTCDay() + 6) % 7))); }
  }

  #close(refocus) {
    if (!this.#ui) return;
    const { pop, scrim, off } = this.#ui;
    this.#ui = null;
    pop.remove(); if (scrim) scrim.remove(); off();
    this.classList.remove('open');
    this.#button.setAttribute('aria-expanded', 'false');
    if (refocus) this.#button.focus();
  }

  #show() {
    if (this.#ui || this.#button.disabled) return;
    const phone = !isWide();
    const chosen = parse(this.#input.value), start = chosen || today();
    this.#view = new Date(Date.UTC(start.getUTCFullYear(), start.getUTCMonth(), 1));
    this.#focus = start;
    const label = document.querySelector(`label[for="${CSS.escape(this.#button.id)}"]`)?.textContent || '';
    const title = h('div', { class: 'bd-title', 'aria-live': 'polite' });
    const prev = h('button', { class: 'btn icon-only', type: 'button', 'aria-label': word(this, 'prev') }, icon(this, 'left'));
    const next = h('button', { class: 'btn icon-only', type: 'button', 'aria-label': word(this, 'next') }, icon(this, 'right'));
    const body = h('div', { class: 'bd-body' });
    const clear = h('button', { class: 'btn ghost', type: 'button', text: word(this, 'clear') });
    const pop = h('div', { class: 'dd-list bd-pop', role: 'dialog', 'aria-label': label },
      phone ? h('div', { class: 'dd-title', text: label }) : null,
      h('div', { class: 'bd-head' }, prev, title, next), body, h('div', { class: 'bd-foot' }, clear));
    const scrim = phone ? h('div', { class: 'dd-scrim' }) : null;
    prev.addEventListener('click', () => { this.#view = addMonths(this.#view, -1); this.#focus = addMonths(this.#focus, -1); this.#render(); });
    next.addEventListener('click', () => { this.#view = addMonths(this.#view, 1); this.#focus = addMonths(this.#focus, 1); this.#render(); });
    clear.addEventListener('click', () => { this.#set(null); this.#close(true); });
    body.addEventListener('click', (e) => {
      const day = e.target.closest('.mg-day');
      if (day) { this.#set(parse(day.dataset.iso)); this.#close(true); }
    });
    pop.addEventListener('keydown', (e) => this.#onKey(e));
    const outside = (e) => { if (!pop.contains(e.target) && !this.#button.contains(e.target)) this.#close(false); };
    const reposition = (e) => { if (!e || !pop.contains(e.target)) this.#place(); };
    document.addEventListener('pointerdown', outside, true);
    addEventListener('resize', reposition); addEventListener('scroll', reposition, true);
    const off = () => { document.removeEventListener('pointerdown', outside, true); removeEventListener('resize', reposition); removeEventListener('scroll', reposition, true); };
    this.#ui = { pop, scrim, title, body, off };
    document.body.append(...(scrim ? [scrim] : []), pop);
    this.classList.add('open');
    this.#button.setAttribute('aria-expanded', 'true');
    this.#render();
    this.#place();
    body.querySelector(`[data-iso="${toIso(this.#focus)}"]`)?.focus();
  }
}

customElements.define('b-date', BDate);
