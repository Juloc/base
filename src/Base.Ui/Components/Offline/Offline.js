// The frame's element of an app with offline sets (decision 908), on every page: it sends what waits (on open, on the way back to the page, when the network comes back and, while something waits, every 30 seconds),
// and asks before a sign-out that would lose what waits. It shows nothing else.
import { sync, waitingCount, wipe } from './offline-core.js';

const pause = (ms) => new Promise((done) => setTimeout(done, ms));

class Offline extends HTMLElement {
  connectedCallback() {
    this.stop = new AbortController();
    const { signal } = this.stop;
    window.addEventListener('online', () => sync(), { signal });
    window.addEventListener('pageshow', (e) => { if (e.persisted) sync(); }, { signal });
    document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') sync(); }, { signal });
    document.addEventListener('submit', (e) => this.leaving(e), { signal, capture: true });
    this.addEventListener('click', (e) => this.answer(e), { signal });
    this.timer = setInterval(async () => { if (document.visibilityState === 'visible' && await waitingCount()) sync(); }, 30000);
    sync();
  }

  disconnectedCallback() {
    this.stop?.abort();
    clearInterval(this.timer);
  }

  // a sign-out: send what waits first; when something is left, ask; then nothing stays on the device
  leaving(event) {
    const form = event.target;
    if (!(form instanceof HTMLFormElement)) return;
    const to = new URL(form.getAttribute('action') ?? '', location.href);
    if (to.origin !== location.origin || to.pathname !== '/sign-out') return;
    event.preventDefault();
    this.signOut(form).catch(() => form.submit());
  }

  async signOut(form) {
    let waiting = await waitingCount();
    if (waiting) {
      await Promise.race([sync(), pause(5000)]);
      waiting = await waitingCount();
    }
    if (!waiting) {
      await this.leave(form);
      return;
    }
    this.form = form;
    const line = this.querySelector('[data-text]');
    line.textContent = line.dataset.w.replace('{n}', String(waiting));
    this.querySelector('[popover]').showPopover();
  }

  answer(event) {
    if (event.target.closest('[data-stay]')) this.querySelector('[popover]').hidePopover();
    else if (event.target.closest('[data-go]')) this.leave(this.form);
  }

  async leave(form) {
    try {
      await wipe();
    } finally {
      form.submit();          // the server's answer also clears the storage of the browser (Clear-Site-Data)
    }
  }
}

customElements.define('b-offline', Offline);
