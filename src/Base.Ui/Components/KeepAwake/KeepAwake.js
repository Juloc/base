// <b-keep-awake>: holds a screen wake lock while the page is open and visible (CODE-06). The tag inside shows only while the lock is held; no API or a refusal is silent.

class BKeepAwake extends HTMLElement {
  #lock = null;
  #asking = false;
  #again = () => { if (document.visibilityState === 'visible') this.#ask(); };
  #leave = () => this.#release();

  connectedCallback() {
    if (!navigator.wakeLock) return;
    document.addEventListener('visibilitychange', this.#again);
    addEventListener('pageshow', this.#again);
    addEventListener('pagehide', this.#leave);
    this.#again();
  }

  disconnectedCallback() {
    document.removeEventListener('visibilitychange', this.#again);
    removeEventListener('pageshow', this.#again);
    removeEventListener('pagehide', this.#leave);
    this.#release();
  }

  #show(held) {
    const tag = this.querySelector('.awake-tag');
    if (tag) tag.hidden = !held;
  }

  async #ask() {
    if (this.#lock || this.#asking) return;
    this.#asking = true;
    try {
      const lock = await navigator.wakeLock.request('screen');
      if (!this.isConnected || lock.released) { await lock.release(); return; }
      this.#lock = lock;
      lock.addEventListener('release', () => { if (this.#lock === lock) { this.#lock = null; this.#show(false); } });
      this.#show(true);
    } catch { this.#show(false); }          // low battery, not allowed, no user yet: no lock, no tag
    finally { this.#asking = false; }
  }

  #release() {
    const lock = this.#lock;
    this.#lock = null;
    this.#show(false);
    lock?.release().catch(() => {});
  }
}

customElements.define('b-keep-awake', BKeepAwake);
