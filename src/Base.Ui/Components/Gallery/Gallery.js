// <b-gallery>: the large picture of a gallery (CODE-06). Without this script every card and preview is a link to the full picture. Form A: a tap on a card shows it large in a dialog. Form B: arrows, a tap on a preview and a swipe change the large picture.
// The arrow keys step in both.

const SWIPE_PX = 40;

class BGallery extends HTMLElement {
  #at = 0;
  #from = null;
  #events = null;

  connectedCallback() {
    this.#events = new AbortController();
    const on = { signal: this.#events.signal };
    this.addEventListener('click', (e) => this.#click(e), on);
    this.addEventListener('keydown', (e) => {
      if ((e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') || (!this.classList.contains('f-b') && !this.querySelector('dialog[open]'))) return;
      e.preventDefault();
      this.#show(this.#at + (e.key === 'ArrowRight' ? 1 : -1));
    }, on);
    const stage = this.querySelector('.gal-stage');
    stage?.addEventListener('pointerdown', (e) => { this.#from = e.clientX; stage.setPointerCapture(e.pointerId); }, on);
    stage?.addEventListener('pointerup', (e) => { if (this.#from !== null && Math.abs(e.clientX - this.#from) > SWIPE_PX) this.#show(this.#at + (e.clientX < this.#from ? 1 : -1)); this.#from = null; }, on);
    stage?.addEventListener('pointercancel', () => { this.#from = null; }, on);
  }

  disconnectedCallback() { this.#events?.abort(); }

  #links() { return [...this.querySelectorAll('.gal-item, .gal-strip a')]; }

  #click(e) {
    const step = e.target.closest('button[data-step]');
    if (step) { this.#show(this.#at + Number(step.dataset.step)); return; }
    const box = this.querySelector('dialog');
    if (box && (e.target === box || e.target.closest('button[data-close]'))) { box.close(); return; }
    const link = e.target.closest('.gal-item, .gal-strip a');
    if (!link || e.button || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    e.preventDefault();
    this.#show(this.#links().indexOf(link));
    box?.showModal();
  }

  #show(to) {
    const links = this.#links();
    const count = links.length;
    if (!count) return;
    this.#at = (to + count) % count;
    const link = links[this.#at], thumb = link.querySelector('img');
    const name = link.querySelector('.gal-cap')?.textContent ?? thumb.alt;
    const big = this.querySelector('.gal-stage > img, dialog > img');
    big.src = link.getAttribute('href');
    big.alt = name;
    this.querySelector('.gal-nav > b').textContent = name;
    if (this.classList.contains('f-b')) {
      links.forEach((l, i) => {
        l.classList.toggle('on', i === this.#at);
        if (i === this.#at) l.setAttribute('aria-current', 'true'); else l.removeAttribute('aria-current');
      });
    }
  }
}

customElements.define('b-gallery', BGallery);
