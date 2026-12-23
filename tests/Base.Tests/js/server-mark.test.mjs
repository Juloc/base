// The mark of a machine gives in the browser what it gives on the server: one table for both (ServerMarkTests.cs).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { colourOf, labelOf } from './ServerMark.mjs';

const examples = JSON.parse(readFileSync(new URL('./server-mark-examples.json', import.meta.url), 'utf8'));

test('colour and label are those of the shared table', () => {
  for (const x of examples) assert.deepEqual({ colour: colourOf(x.key, x.colour), label: labelOf(x.name, x.label) }, x.expect, x.name);
});
