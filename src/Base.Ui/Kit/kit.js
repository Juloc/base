// The slider (class "rng", FormSlider): keeps --p, the share of the knob in percent, which the stylesheet paints as the filled part of the bar (CODE-06, no build). Without this script the slider
// works and posts as any range input; only its bar stays the soft track. One listener on the document, so a slider the page adds later is kept too.
const share = (input) => {
  const min = Number(input.min || 0), max = Number(input.max || 100), span = max - min;
  const rv = input.closest('.field')?.querySelector('.rv'); if (rv) rv.textContent = input.value;
  input.style.setProperty('--p', (span > 0 ? Math.min(100, Math.max(0, ((Number(input.value) - min) / span) * 100)) : 0) + '%');
};
document.addEventListener('input', (e) => { if (e.target instanceof HTMLInputElement && e.target.classList.contains("rng")) share(e.target); });
for (const input of document.querySelectorAll('input.rng')) share(input);

// The sheet (class "sheet" on a <dialog>): a button with data-sheet-open="<id>" opens the modal sheet of that id, a button with data-sheet-close inside it closes it (Escape and a click on the dim page close it as the browser has it).
// A sheet that is a page of its own (class "as-page") is open already and needs none of this. The segmented choice (.mini) and the switch move without script.
document.addEventListener('click', (e) => {
  const target = e.target instanceof Element ? e.target : null;
  const open = target?.closest('[data-sheet-open]');
  if (open) { const d = document.getElementById(open.getAttribute('data-sheet-open')); if (d instanceof HTMLDialogElement && !d.open) d.showModal(); return; }
  const close = target?.closest('[data-sheet-close]');
  if (close) { const d = close.closest('dialog'); if (d instanceof HTMLDialogElement) d.close(); return; }
  if (target instanceof HTMLDialogElement && target.classList.contains('sheet') && target.open && !target.classList.contains('as-page')) target.close();
});
