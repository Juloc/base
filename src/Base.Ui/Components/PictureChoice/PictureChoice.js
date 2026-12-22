// <b-picks>: the choice with pictures (PictureChoice). The radios work alone; this script only brings the chosen picture into view when the row swipes (a phone), once it has a size (a dialog that opens later).
class BPicks extends HTMLElement {
  #watch = null;

  connectedCallback() {
    this.#watch ??= new ResizeObserver(() => this.#centre());
    this.#watch.observe(this);
  }

  disconnectedCallback() { this.#watch?.disconnect(); }

  // only sideways, and only this row: the page does not scroll
  #centre() {
    const chosen = this.querySelector('input:checked')?.closest('.picpick');
    if (!chosen || this.scrollWidth <= this.clientWidth) return;
    this.scrollLeft = chosen.offsetLeft - (this.clientWidth - chosen.offsetWidth) / 2;
  }
}

customElements.define('b-picks', BPicks);
