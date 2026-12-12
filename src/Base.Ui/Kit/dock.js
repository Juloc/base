// The helper of an app that shows sub-items as pills in the dock of the hub's desk (decision 475; BaseAppOptions.Dock). The page loads it by itself when the app opted in and the hub may frame it.
//
//   baseDock.set([{ id: 'w1', title: 'Terminal', active: true, count: 2, icon: 'data:image/png;base64,...' }])   // replaces the pills; [] removes them
//   baseDock.onPick((id) => ...)                                                                              // the person clicked a pill; returns a function that stops listening
//
// It posts to window.parent ONLY, with the target origin of the desk, never a wildcard: the browser then delivers the message to nobody else. The desk origin is the one meta element the SERVER wrote from the hub the app
// is connected to (the same origin it allows in frame-ancestors); document.referrer is empty here (the desk frames with no-referrer) and location.ancestorOrigins does not exist in every browser, so neither is used. Nothing is
// sent, and nothing heard, when the page is not framed or has no desk origin. Messages are taken only from the parent window at exactly that origin.
const meta = document.querySelector('meta[name="base-desk"]');
const desk = (() => {
  try { const o = new URL(meta?.content ?? '').origin; return o === meta.content && /^https?:$/.test(new URL(o).protocol) ? o : ''; } catch { return ''; }
})();
const framed = window.parent !== window && desk !== '';
const picks = new Set();
let last = null;      // the items as last set (null: none yet)

const clean = (item) => {
  const o = { id: String(item?.id ?? ''), title: String(item?.title ?? ''), active: item?.active === true };
  if (Number.isInteger(item?.count)) o.count = item.count;
  if (typeof item?.icon === 'string') o.icon = item.icon;
  return o;
};

const send = () => {
  if (!framed || last === null) return;
  try { window.parent.postMessage({ t: 'base.dock', items: last }, desk); } catch { /* not clonable: nothing is sent */ }
};

export const baseDock = {
  set(items) { last = Array.isArray(items) ? items.map(clean) : []; send(); },
  onPick(fn) { if (typeof fn !== 'function') return () => {}; picks.add(fn); return () => picks.delete(fn); },
};

if (framed) {
  addEventListener('message', (e) => {
    if (e.source !== window.parent || e.origin !== desk) return;
    const d = e.data;
    if (d === null || typeof d !== 'object') return;
    if (d.t === 'base.dock.hello') send();         // the desk's frame loaded: say again what is shown
    else if (d.t === 'base.dock.pick' && typeof d.id === 'string') for (const fn of [...picks]) { try { fn(d.id); } catch { /* one listener's mistake does not stop the others */ } }
  });
}

window.baseDock = baseDock;
