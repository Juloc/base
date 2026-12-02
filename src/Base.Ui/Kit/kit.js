// The slider (class "rng", FormSlider): keeps --p, the share of the knob in percent, which the stylesheet paints as the filled part of the bar (CODE-06, no build). Without this script the slider
// works and posts as any range input; only its bar stays the soft track. One listener on the document, so a slider the page adds later is kept too.
const share = (input) => {
  const min = Number(input.min || 0), max = Number(input.max || 100), span = max - min;
  input.style.setProperty('--p', (span > 0 ? Math.min(100, Math.max(0, ((Number(input.value) - min) / span) * 100)) : 0) + '%');
};
document.addEventListener('input', (e) => { if (e.target instanceof HTMLInputElement && e.target.classList.contains("rng")) share(e.target); });
for (const input of document.querySelectorAll('input.rng')) share(input);
