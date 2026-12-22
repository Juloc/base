// The address a dialog may be fetched from (decision 483, SEC-05): the page's own origin only, over http or https. Anything else (another origin, a script: or data: address, a
// protocol-relative address that names another host) is null, and the link is then followed as a plain link. Returns path and query, nothing else. Pure: run in node by DialogHostTests.
export function dialogUrl(href, base) {
  if (typeof href !== 'string' || href.length === 0 || href.length > 2048) return null;
  try {
    const here = new URL(base);
    const url = new URL(href, here);
    if (url.protocol !== 'http:' && url.protocol !== 'https:') return null;
    if (url.origin !== here.origin) return null;
    return url.pathname + url.search;
  } catch { return null; }
}

// Which files of the fetched card page are still missing here: the addresses (path and query) of this origin that no element of this page names yet, each once. Another origin is never loaded. Pure, run in node.
export function dialogAssets(wanted, have, base) {
  const got = new Set(have.map((a) => dialogUrl(a, base)).filter(Boolean));
  const missing = [];
  for (const a of wanted) {
    const url = dialogUrl(a, base);
    if (url && !got.has(url)) { got.add(url); missing.push(url); }
  }
  return missing;
}
