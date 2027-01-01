// <b-going> (decision 1176): a thin bar at the top while the next page loads, where the browser has no loading sign of its own: a page in a frame (window.parent) or an installed app. It only watches the navigation and
// sets attributes: it changes no page and takes no navigation over (UI-32; b-softnav, the one part that does, is not touched). Without the Navigation API there is nothing. Nothing is shown for the first 120 ms.
// Ended by: pagehide, pageshow (back from the browser's memory), navigatesuccess (a soft change), navigateerror and the abort of the navigation (cancelled, "stay" at a question, stop), and, for a file to save or
// a 204, which no event of the browser tells: the cookie the server sets with such an answer (StayedMark.cs). The 60 s are a last net for an answer of another server.

const SHOW_AFTER = 120;
const LOOK = 150;           // how often the cookie is looked at while the bar runs
const GIVE_UP = 60_000;
const COOKIE = 'b_stayed';
const APP_WINDOW = '(display-mode: standalone), (display-mode: minimal-ui), (display-mode: fullscreen)';

/** Whether a navigation gets the bar: another document of a web address, in a frame or an installed app; not a hash change, not the page's own change of the address, not a download. */
export function counts({ framed, installed, hashChange, sameDocument, download, url }) {
  if (!framed && !installed) return false;
  if (hashChange || sameDocument || (download !== null && download !== undefined)) return false;
  return /^https?:/i.test(url ?? '');
}

const stayed = () => document.cookie.split('; ').find((c) => c.startsWith(COOKIE + '='))?.slice(COOKIE.length + 1) ?? '';

let end = () => {};         // of the navigation that is shown now

function begin(event) {
  end();
  const root = document.documentElement;
  const pressed = event.sourceElement?.closest?.('a[href], area[href], button, [role="button"]') ?? event.sourceElement;
  const before = stayed();
  const done = new AbortController();
  let watch = 0;
  end = () => {
    end = () => {};
    done.abort();
    clearTimeout(show);
    clearTimeout(cap);
    clearInterval(watch);
    root.removeAttribute('data-going');
    pressed?.removeAttribute?.('data-going');
  };
  const show = setTimeout(() => {
    if (event.defaultPrevented) end(); else root.setAttribute('data-going', 'on');
  }, SHOW_AFTER);
  const cap = setTimeout(() => end(), GIVE_UP);
  watch = setInterval(() => { if (event.defaultPrevented || stayed() !== before) end(); }, LOOK);
  pressed?.setAttribute?.('data-going', '');
  event.signal.addEventListener('abort', () => end(), { signal: done.signal });
}

function onNavigate(event) {
  const wanted = counts({
    framed: window.parent !== window, installed: matchMedia(APP_WINDOW).matches, hashChange: event.hashChange,
    sameDocument: event.destination.sameDocument, download: event.downloadRequest, url: event.destination.url,
  });
  if (wanted && !event.defaultPrevented) begin(event);
}

let listening = false;

if (typeof customElements !== 'undefined') {
  customElements.define('b-going', class extends HTMLElement {
    connectedCallback() {
      if (listening || !window.navigation) return;
      listening = true;
      navigation.addEventListener('navigate', onNavigate);
      for (const type of ['navigatesuccess', 'navigateerror']) navigation.addEventListener(type, () => end());
      for (const type of ['pagehide', 'pageshow']) addEventListener(type, () => end());
    }
  });
}
