// What <b-swap> decides without touching the page (decision 627). Pure: run in node by SwapTests.
const NAME = /^[a-z0-9._-]{1,40}$/;
const MAX = 20;

/** The part names of a data-parts value: valid ones only, once each, at most 20, in the order written. */
export function partNames(value) {
  if (typeof value !== 'string') return [];
  const names = [];
  for (const name of value.split(/\s+/)) if (NAME.test(name) && !names.includes(name) && names.length < MAX) names.push(name);
  return names;
}

/** Whether the answer of the post may be swapped into this page: a good status, a page of html, of this origin and of the page the person is on (a sign-in page or another page is not swapped in). */
export function swappable({ ok, type, answerUrl, pageUrl }) {
  if (!ok || typeof type !== 'string' || !type.includes('text/html')) return false;
  try {
    const answer = new URL(answerUrl), page = new URL(pageUrl);
    return answer.origin === page.origin && answer.pathname === page.pathname;
  } catch { return false; }
}

/** Whether the form may be posted in the background at all: a post to this origin that a script can send as it stands (no file inside). */
export function postable({ method, action, pageUrl, enctype, hasFile }) {
  if (String(method).toLowerCase() !== 'post' || hasFile) return false;
  if (enctype && enctype !== 'application/x-www-form-urlencoded') return false;
  try { return new URL(action, pageUrl).origin === new URL(pageUrl).origin; } catch { return false; }
}

/** The way from a part down to a node inside it: the index of each step among its siblings (empty: the part itself). Null when the node is not inside. */
export function pathTo(root, node) {
  const path = [];
  for (let n = node; n !== root; n = n.parentNode) {
    if (!n || !n.parentNode) return null;
    path.push(Array.prototype.indexOf.call(n.parentNode.childNodes, n));
  }
  return path.reverse();
}

/** The node at the end of such a way in another tree, or null when the new part has no such place. */
export function nodeAt(root, path) {
  let n = root;
  for (const i of path) {
    n = n.childNodes && n.childNodes[i];
    if (!n) return null;
  }
  return n;
}
