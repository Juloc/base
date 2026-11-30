// <b-feed>: a feed that follows a server-sent event stream (CODE-06). The server wrote the first rows, so without script it is a plain list. The stream's address is data-stream (this origin only); each event's data
// is ONE row of markup the server's writer made (encoded there), and it is put on top through the one fragment function. A button pauses: rows wait (and are counted) until it resumes. Rows beyond data-max drop off at the
// bottom. The words come from data- attributes written by the server. add(markup) is the same as an event, for a page that gets rows another way.
import { fragment, h, icon, word } from './dom.js';

class BFeed extends HTMLElement {
  #list = null;
  #empty = null;
  #toggle = null;
  #waiting = null;
  #source = null;
  #queue = [];
  #paused = false;
  #max = 40;

  connectedCallback() {
    this.#list = this.querySelector('.feed-list');
    this.#empty = this.querySelector('.feed-empty');
    this.#toggle = this.querySelector('.feed-toggle');
    this.#waiting = this.querySelector('.feed-waiting');
    if (!this.#list) return;
    this.#max = Number.parseInt(this.dataset.max, 10) || 40;
    if (this.#toggle) this.#toggle.addEventListener('click', () => (this.#paused ? this.resume() : this.pause()));
    this.#paint();
    const address = this.dataset.stream ? new URL(this.dataset.stream, location.href) : null;
    if (address && address.origin === location.origin && typeof EventSource === 'function') {   // a stream of this server only
      this.#source = new EventSource(address);
      this.#source.addEventListener('message', (event) => this.add(event.data));
    }
  }

  disconnectedCallback() {
    if (this.#source) { this.#source.close(); this.#source = null; }
  }

  get paused() { return this.#paused; }

  /** Puts the rows of a piece of markup on top (or, while paused, in the queue). Only <li class="feed-row"> are taken. */
  add(markup) {
    const rows = [...fragment(markup).querySelectorAll('li.feed-row')].reverse();     // the first of the piece ends on top
    if (!rows.length) return;
    if (this.#paused) { this.#queue.unshift(...rows.reverse()); this.#queue.length = Math.min(this.#queue.length, this.#max); this.#paint(); return; }
    for (const row of rows) this.#insert(row);
  }

  pause() { this.#paused = true; this.#paint(); }

  resume() {
    this.#paused = false;
    const waiting = this.#queue.reverse();
    this.#queue = [];
    for (const row of waiting) this.#insert(row);
    this.#paint();
  }

  #insert(row) {
    if (this.#empty) this.#empty.hidden = true;
    this.#list.prepend(row);
    row.classList.add('flash');
    row.addEventListener('animationend', () => row.classList.remove('flash'), { once: true });
    while (this.#list.children.length > this.#max) this.#list.lastElementChild.remove();
  }

  #paint() {
    this.classList.toggle('paused', this.#paused);
    if (this.#toggle) {
      this.#toggle.replaceChildren(icon(this, this.#paused ? 'play' : 'pause'), h('span', { text: word(this, this.#paused ? 'resume' : 'pause') }));
      this.#toggle.setAttribute('aria-pressed', String(this.#paused));
    }
    if (this.#waiting) this.#waiting.textContent = this.#queue.length ? word(this, 'waiting').replace('{n}', String(this.#queue.length)) : '';
  }
}

customElements.define('b-feed', BFeed);
