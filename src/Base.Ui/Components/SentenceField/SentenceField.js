// <b-sentence data-read="/path">: the field of SentenceField.cs. The server reads the sentence (one reader for the plate, the marks and the saved thing): after typing stops the form is posted to that path and the
// plate (.sf-said, with the places of the understood words) is taken from the answer. Without this script the form adds as it is.

class BSentence extends HTMLElement {
  #field = null;
  #timer = 0;
  #asked = '';
  #marks = [];          // [{ from, length, word }]: a mark stays only while its word still stands there
  #abort = null;

  #input = () => {
    clearTimeout(this.#timer);
    this.#empty();
    if (this.#field.value !== this.#asked) this.#timer = setTimeout(() => this.#read(), 250);
  };

  #mark = (event) => {
    const { text, marks } = event.detail;
    for (const m of this.#marks) if (text.slice(m.from, m.from + m.length) === m.word) marks.push({ from: m.from, length: m.length });
  };

  connectedCallback() {
    const field = this.querySelector('.mf-input');
    if (!field || !this.dataset.read || this.#field) return;
    this.#field = field;
    this.classList.add('sf-js');
    field.addEventListener('input', this.#input);
    field.addEventListener('marks', this.#mark);
    this.#empty();
    if (field.value) this.#read();
  }

  disconnectedCallback() {
    if (!this.#field) return;
    clearTimeout(this.#timer);
    this.#abort?.abort();
    this.#field.removeEventListener('input', this.#input);
    this.#field.removeEventListener('marks', this.#mark);
    this.#field = null;
  }

  // the plate shows once it holds a reading and something is typed
  #empty() {
    const said = this.querySelector('.sf-said');
    this.querySelector('.sf-plate')?.classList.toggle('sf-empty', !this.#field.value.trim() || !said?.firstChild);
  }

  async #read() {
    const field = this.#field;
    if (!field) return;
    const text = field.value;
    this.#asked = text;
    this.#abort?.abort();
    if (!text.trim()) { this.#marks = []; this.#empty(); return; }
    this.#abort = new AbortController();
    let said = null;
    try {
      const answer = await fetch(this.dataset.read, { method: 'POST', credentials: 'same-origin', signal: this.#abort.signal, headers: { 'X-Base': '1', Accept: 'text/html' }, body: new URLSearchParams(new FormData(field.form)) });
      if (answer.ok) said = new DOMParser().parseFromString(await answer.text(), 'text/html').querySelector('.sf-said');
    } catch { return; }          // offline or overtaken: the plate stays as it was, the add still works
    if (!said || this.#field !== field || this.#asked !== text) return;
    const copy = document.importNode(said, true);
    this.querySelector('.sf-said')?.replaceWith(copy);
    this.#marks = (copy.dataset.spans || '').split(',').filter(Boolean).map((s) => {
      const [from, length] = s.split(':').map(Number);
      return { from, length, word: text.slice(from, from + length) };
    });
    this.#empty();
    field.dispatchEvent(new Event('input'));          // the field paints the marks again; the text is the one just read, so nothing is asked twice
  }
}

customElements.define('b-sentence', BSentence);
