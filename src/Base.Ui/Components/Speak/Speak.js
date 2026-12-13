// <b-speak>: a button that speaks its text with the browser's speech synthesis (CODE-06). The button is written hidden and shown only where the browser can speak, so without script or without speech nothing that does not work is on the page.
// A press picks the voice of the exact language, else one of the same language (Indonesian also as "in-", some systems name it so), and with none shows the quiet line next to the button and speaks nothing: never with a wrong voice.
const rateOf = (text) => { const rate = parseFloat(text); return Number.isFinite(rate) ? Math.min(1.5, Math.max(0.5, rate)) : 1; };
const tag = (lang) => lang.replace('_', '-').toLowerCase();
const primary = (lang) => { const p = tag(lang).split('-')[0]; return p === 'in' ? 'id' : p; };

function voiceFor(synth, lang) {
  const want = tag(lang);
  let close = null;
  for (const voice of synth.getVoices()) {
    const have = tag(voice.lang || '');
    if (have === want) return voice;
    if (!close && primary(have) === primary(want)) close = voice;
  }
  return close;
}

class BSpeak extends HTMLElement {
  #button = null;
  #hint = null;
  #onClick = (event) => { event.preventDefault(); event.stopPropagation(); this.#speak(); };      // a press on the speaker must not open the row it stands in

  connectedCallback() {
    const synth = window.speechSynthesis;
    if (!synth || typeof SpeechSynthesisUtterance === 'undefined') return;
    this.#button = this.querySelector('button[data-speak]');
    this.#hint = this.querySelector('.speak-hint');
    if (!this.#button) return;
    this.#button.hidden = false;
    this.#button.addEventListener('click', this.#onClick);
    synth.getVoices();      // the voices of some browsers arrive late; ask once so the first press already finds them
  }

  disconnectedCallback() {
    this.#button?.removeEventListener('click', this.#onClick);
  }

  #speak() {
    const synth = window.speechSynthesis;
    const lang = this.#button.getAttribute('data-lang') || '';
    const voice = voiceFor(synth, lang);
    if (this.#hint) this.#hint.hidden = voice !== null;
    if (!voice) return;
    synth.cancel();
    const utterance = new SpeechSynthesisUtterance(this.#button.getAttribute('data-speak') || '');
    utterance.lang = voice.lang || lang;
    utterance.voice = voice;
    utterance.rate = rateOf(this.#button.getAttribute('data-rate'));
    this.#button.classList.add('speaking');
    const done = () => this.#button.classList.remove('speaking');
    utterance.addEventListener('end', done);
    utterance.addEventListener('error', done);
    synth.speak(utterance);
  }
}

customElements.define('b-speak', BSpeak);
