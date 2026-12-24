// What a script does when the server's page is another one than the one shown (a job ended, a passkey was added): it reads the page and exchanges ONE part of it (swapIn of Swap.js; decision 995), never the whole page. Only this
// server's html is parsed, no script of it runs (inert), its new stylesheets are linked first and its new modules started after. Where the answer cannot be put into this page (the server's files are new, another content policy,
// no such part) it says so and the caller decides.
import { linked, inert } from './dom.js';
import { good, assetPlan, finalUrl } from './SoftNavPlan.js';
import { swapIn } from './Swap.js';
import { retryMs, GONE_AFTER_MS } from './JobKeyPlan.js';

/** True while the new part is being put in: an element that connects now was written with the page (it starts nothing that a page just written would not). */
export let writing = false;

const assets = (doc) => [...doc.querySelectorAll('link[rel="stylesheet"], script[type="module"][src]')].map((el) => el.getAttribute('href') ?? el.getAttribute('src'));

/** The page at <address> (of this server): { doc, url, scripts }, or { cannot: true } when it cannot be taken into this one. Throws when the server does not answer. */
export async function readPage(address = location.href) {
  const url = new URL(address, location.href);
  if (url.origin !== location.origin) return { cannot: true };
  const answer = await fetch(url, { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'text/html' }, signal: AbortSignal.timeout(20000) });
  if (answer.status >= 500) throw new Error('status ' + answer.status);
  if (!good({ status: answer.status, type: answer.headers.get('Content-Type'), answerUrl: answer.url, pageUrl: location.href })) return { cannot: true };
  const doc = new DOMParser().parseFromString(await answer.text(), 'text/html');
  const plan = assetPlan(assets(document), assets(doc));
  if (plan.stale || document.querySelector('meta[name="style-nonce"]') || doc.querySelector('meta[name="style-nonce"]')) return { cannot: true };
  await linked(plan.styles);
  return { doc: inert(doc), url: finalUrl(answer.url, url), scripts: plan.scripts };
}

// a field the person is typing into is not taken away under their hands
const typed = () => {
  const f = document.activeElement;
  return !!f?.matches?.('textarea, input:not([type=checkbox], [type=radio], [type=button], [type=submit], [type=hidden])') && f.value !== f.defaultValue;
};
const left = async () => { while (typed()) await new Promise((r) => document.addEventListener('focusout', () => setTimeout(r, 0), { once: true })); };

/**
 * Puts the part <name> (data-swap) of the page as the server writes it now in the place of this one; without a name, the content of the page (its <main>). Focus, scroll place and the counts of the menu stay (swapIn).
 * A server that is away is asked again, quietly, for some minutes. Answers 'done', 'cannot' (load the page the plain way if it must be seen) or 'away'.
 */
export async function exchange(name, address = location.href) {
  const since = Date.now();
  let got;
  for (let n = 1; !got; n++) {
    try { got = await readPage(address); } catch {
      const awayMs = Date.now() - since;
      if (awayMs >= GONE_AFTER_MS) return 'away';
      await new Promise((r) => setTimeout(r, retryMs(n, { hidden: document.hidden, awayMs })));
    }
  }
  if (got.cannot) return 'cannot';
  await left();
  const part = name ?? 'page';
  if (name === undefined || name === null) for (const doc of [document, got.doc]) doc.querySelector('main')?.setAttribute('data-swap', part);
  const x = scrollX, y = scrollY;
  writing = true;
  let done;
  try { done = swapIn(got.doc, [part], document.body, document.activeElement, false); } finally { writing = false; }
  if (!done) return 'cannot';
  if (!name) document.title = got.doc.title;
  if (got.url && address === location.href) history.replaceState(history.state, '', got.url);
  scrollTo(x, y);
  for (const src of got.scripts) {
    if (document.head.querySelector(`script[src="${src}"]`)) continue;
    const script = document.createElement('script');
    script.type = 'module';
    script.src = src;
    document.head.append(script);
  }
  return 'done';
}
