// The keys of a number field (FormControl.Steps): one step a press, held down it goes on; the field keeps its limits (stepUp and stepDown). A key of the keyboard presses once (a click with no pointer).
let timer = 0;
const stop = () => { clearTimeout(timer); timer = 0; };
const keyOf = (e) => (e.target instanceof Element ? e.target.closest('.num-steps > button[data-by]') : null);
const step = (key) => {
  const input = key.parentElement.querySelector('input');
  if (!input || input.disabled || input.readOnly) return false;
  const was = input.value;
  if (key.dataset.by === '1') input.stepUp(); else input.stepDown();
  if (input.value === was) return false;
  input.dispatchEvent(new Event('input', { bubbles: true }));
  input.dispatchEvent(new Event('change', { bubbles: true }));
  return true;
};
document.addEventListener('pointerdown', (e) => {
  const key = keyOf(e);
  if (!key || e.button !== 0) return;
  stop();
  if (!step(key)) return;
  const again = (wait) => { timer = setTimeout(() => { if (key.isConnected && step(key)) again(80); }, wait); };
  again(450);
});
for (const end of ['pointerup', 'pointercancel', 'blur']) addEventListener(end, stop, true);
// a finger that slides off the key lets go
document.addEventListener('pointerout', (e) => { if (keyOf(e) && !keyOf(e).contains(e.relatedTarget)) stop(); });
document.addEventListener('click', (e) => { const key = keyOf(e); if (key && e.detail === 0) step(key); });
document.addEventListener('contextmenu', (e) => { if (keyOf(e)) e.preventDefault(); });
