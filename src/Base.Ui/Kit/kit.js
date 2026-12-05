// The slider (class "rng", FormSlider): keeps --p, the share of the knob in percent, which the stylesheet paints as the filled part of the bar (CODE-06, no build). Without this script the slider
// works and posts as any range input; only its bar stays the soft track. One listener on the document, so a slider the page adds later is kept too.
const share = (input) => {
  const min = Number(input.min || 0), max = Number(input.max || 100), span = max - min;
  const rv = input.closest('.field, .fld')?.querySelector('.rv'); if (rv) rv.textContent = input.value + (rv.textContent.trim().endsWith('%') ? ' %' : '');
  input.style.setProperty('--p', (span > 0 ? Math.min(100, Math.max(0, ((Number(input.value) - min) / span) * 100)) : 0) + '%');
};
document.addEventListener('input', (e) => { if (e.target instanceof HTMLInputElement && e.target.classList.contains("rng")) share(e.target); });
for (const input of document.querySelectorAll('input.rng')) share(input);

// The sheet (class "sheet" on a <dialog>): a button with data-sheet-open="<id>" opens the sheet of that id (the open attribute: the page stays usable, DIALOG-01), a button with data-sheet-close inside it closes it.
// A sheet that is a page of its own (class "as-page") is open already and needs none of this. The segmented choice (.mini) and the switch move without script.
document.addEventListener('click', (e) => {
  const target = e.target instanceof Element ? e.target : null;
  const open = target?.closest('[data-sheet-open]');
  if (open) { const d = document.getElementById(open.getAttribute('data-sheet-open')); if (d instanceof HTMLDialogElement) d.setAttribute('open', ''); return; }
  const close = target?.closest('[data-sheet-close]');
  if (close) { const d = close.closest('dialog'); if (d instanceof HTMLDialogElement) d.removeAttribute('open'); return; }
  
});

// Escape on a dialog written as a page (.sheet.as-page, DialogCard): it follows the cross in the head, the link back, exactly as a click on it does. What is open on top closes first: a dropdown, a menu, a popover, a split
// button, a question; so the state is read before the others have handled the key (capture), and acted on after them (bubble). Nothing while a text is being composed (IME). Without script the page is as it was (PAGE-01).
let escapeBusy = false;
document.addEventListener('keydown', (e) => {
  escapeBusy = e.key === 'Escape' && !!document.querySelector('.dd-list, .menu:popover-open, [popover]:popover-open, details[open], .dialog[open], .leave[open]');
}, true);
document.addEventListener('keydown', (e) => {
  if (e.key !== 'Escape' || e.defaultPrevented || e.isComposing || e.keyCode === 229 || e.altKey || e.ctrlKey || e.metaKey || escapeBusy) return;
  const back = document.querySelector('.sheet.as-page:not(.cat-demo *) > .sheet-head a[href]');
  if (back instanceof HTMLElement) back.click();
});

// The segmented choice made of buttons (.mini): a thumb that slides to the pressed button; the switch that is a button (.sw, role="switch"); the stepper (.step) rolls its number. Markup written for the Family Design page works as it is.
const place = (m) => {
  const bs = [...m.querySelectorAll(':scope > button')];
  if (!bs.length) return;
  let t = m.querySelector(':scope > .thumb');
  if (!t) { t = document.createElement('span'); t.className = 'thumb'; t.setAttribute('aria-hidden', 'true'); m.prepend(t); }
  t.style.transform = 'translateX(' + Math.max(0, bs.findIndex((b) => b.getAttribute('aria-pressed') === 'true')) * 100 + '%)';
};
for (const m of document.querySelectorAll('.mini')) place(m);
document.addEventListener('click', (e) => {
  const t = e.target instanceof Element ? e.target : null;
  const seg = t?.closest('.mini > button');
  if (seg) { const m = seg.parentElement; for (const b of m.querySelectorAll(':scope > button')) b.setAttribute('aria-pressed', String(b === seg)); place(m); return; }
  const sw = t?.closest('button.sw[role="switch"]');
  if (sw) { sw.setAttribute('aria-checked', String(sw.getAttribute('aria-checked') !== 'true')); return; }
  const st = t?.closest('.step > button');
  if (st) { const s = st.parentElement, n = s.querySelector('b'), bs = s.querySelectorAll(':scope > button'); if (!n) return; const v = Math.max(5, (parseInt(n.textContent) || 0) + (st === bs[0] ? -5 : 5)); n.replaceChildren(); const sp = document.createElement('span'); sp.textContent = String(v); n.append(sp); }
});

// The eye of a password field (.pw, FormControl.Reveal): a plain button that turns the field to text and back. The button stays hidden until this script has marked the page (data-live on the root), so without script the field is the plain password field.
document.documentElement.setAttribute('data-live', '');     // on the page, not on each field: a field that comes later (a dialog fetched over the page) has its eye too
document.addEventListener('click', (e) => {
  const eye = e.target instanceof Element ? e.target.closest('.pw-eye') : null;
  const input = eye ? document.getElementById(eye.getAttribute('aria-controls') || '') : null;
  if (!(input instanceof HTMLInputElement)) return;
  const show = input.type === 'password';
  input.type = show ? 'text' : 'password';
  eye.setAttribute('aria-pressed', String(show));
});

// The recovery codes (.rc, shown once): the Copy button puts the codes on the clipboard, one per line. It stays hidden until this script has marked the page (as the eye above); the Download link is a plain link and needs no script.
// When the browser refuses the clipboard the codes are selected, so the person can copy them by hand.
document.addEventListener('click', async (e) => {
  const button = e.target instanceof Element ? e.target.closest('.rc-copy') : null;
  const list = button?.closest('.rc')?.querySelector('.codes');
  if (!button || !list) return;
  const text = [...list.children].map((c) => c.textContent).join('\n');
  try { await navigator.clipboard.writeText(text); }
  catch { const r = document.createRange(); r.selectNodeContents(list); const s = getSelection(); s.removeAllRanges(); s.addRange(r); return; }
  button.setAttribute('data-done', '');
  setTimeout(() => button.removeAttribute('data-done'), 2500);
});

// The settings form (Form.Settings, SaveBar, SHELL-03). Its save bar shows only while a field differs from its FIRST value (the value the server wrote, read from the defaults of the controls, so a browser that restores typed values on a
// back step still shows the bar); "Discard" puts the first values back. A click on a link or a menu entry while a form is changed opens the question that stands after the form (Save, Discard, Stay); the browser's own question stands for
// closing the tab and the back button. Without this script the save button is always there and nothing asks (PAGE-01). The hidden fields the server and this script add (token, form id, leave, next) are no field of the person.
const SKIP = new Set(['_token', '_form', 'leave', 'next']);
const values = (form, live) => {
  const out = [];
  for (const el of form.elements) {
    if (!el.name || el.disabled || SKIP.has(el.name)) continue;
    if (el instanceof HTMLInputElement) {
      if (['hidden', 'submit', 'button', 'reset', 'file', 'image'].includes(el.type)) continue;
      if (el.type === 'checkbox' || el.type === 'radio') { if (live ? el.checked : el.defaultChecked) out.push(el.name + '=' + (el.getAttribute('value') ?? 'on')); }
      else out.push(el.name + '=' + (live ? el.value : el.defaultValue));
    } else if (el instanceof HTMLTextAreaElement) out.push(el.name + '=' + (live ? el.value : el.defaultValue));
    else if (el instanceof HTMLSelectElement) {
      const chosen = [...el.options].filter((o) => (live ? o.selected : o.defaultSelected));
      if (!chosen.length && !el.multiple && el.options.length) chosen.push(el.options[0]);
      for (const o of chosen) out.push(el.name + '=' + o.value);
    }
  }
  return out.join('\n');
};
const settingsForm = (el) => (el instanceof Element ? el.closest('form[data-settings]') : null);
const refresh = (form) => form.toggleAttribute('data-dirty', values(form, true) !== values(form, false));
const dirtyForm = () => document.querySelector('form[data-settings][data-dirty]');
let leaving = false;                                   // set while the page is being left on purpose (a saved form, a discarded change): the browser's own question stays out of the way
for (const form of document.querySelectorAll('form[data-settings]')) { refresh(form); form.addEventListener('submit', () => { leaving = true; }); }
for (const type of ['input', 'change']) document.addEventListener(type, (e) => { const f = settingsForm(e.target); if (f) refresh(f); });
window.addEventListener('pageshow', () => { for (const form of document.querySelectorAll('form[data-settings]')) refresh(form); leaving = false; });
document.addEventListener('click', (e) => {
  const discard = e.target instanceof Element ? e.target.closest('[data-discard]') : null;
  const form = settingsForm(discard);
  if (!discard || !form) return;
  form.reset();
  for (const select of form.querySelectorAll('select')) select.dispatchEvent(new Event('change', { bubbles: true }));       // a dropdown paints from its select
  refresh(form);
});
window.addEventListener('beforeunload', (e) => { if (!leaving && dirtyForm()) { e.preventDefault(); e.returnValue = ''; } });

const ask = (form, go) => {
  const dialog = form.nextElementSibling;
  if (!(dialog instanceof HTMLDialogElement) || !dialog.classList.contains('leave')) { go.discard(); return; }
  dialog.leave = { form, go };
  dialog.setAttribute('open', '');       // the open attribute, as every sheet (DIALOG-01)
};
document.addEventListener('click', (e) => {
  const button = e.target instanceof Element ? e.target.closest('[data-leave]') : null;
  const dialog = button?.closest('dialog.leave');
  if (!button || !dialog?.leave) return;
  const { form, go } = dialog.leave, what = button.getAttribute('data-leave');
  dialog.removeAttribute('open');
  if (what === 'discard') { leaving = true; go.discard(); }
  else if (what === 'save') {
    const field = (name) => form.querySelector('input[name="' + name + '"]') ?? form.appendChild(Object.assign(document.createElement('input'), { type: 'hidden', name }));
    field('leave').value = '1';
    field('next').value = go.next;
    form.requestSubmit(form.querySelector('.save-bar button[type="submit"]') ?? undefined);       // the save button is the submitter: a form that tells its steps apart by the button's name keeps working
  }
});
document.addEventListener('click', (e) => {
  if (e.defaultPrevented || !(e.target instanceof Element) || e.target.closest('dialog.leave')) return;
  const form = dirtyForm();
  if (!form) return;
  const link = e.target.closest('a[href]');
  if (link) {
    if (e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey || (link.target && link.target !== '_self') || link.hasAttribute('download')) return;
    const url = new URL(link.href, location.href);
    if (url.origin !== location.origin || (url.pathname === location.pathname && url.search === location.search && url.hash)) return;       // another place, or a spot of this page
    e.preventDefault();
    const to = url.pathname + url.search + url.hash;
    ask(form, { next: to, discard: () => location.assign(to) });
    return;
  }
  // a menu entry that is a button of another form (the light, the language, sign out): saving stays on this page, discarding sends the entry
  const entry = e.target.closest('.menu button[type="submit"]');
  if (entry && entry.form && entry.form !== form) {
    e.preventDefault();
    ask(form, { next: location.pathname + location.search, discard: () => entry.form.requestSubmit(entry) });
  }
}, true);
