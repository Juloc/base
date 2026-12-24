// The words of a filter's field (FitNames.js): the cases are the same FitNames.cs is run with (fit-names.json).
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fitNames } from './FitNames.js';

for (const c of JSON.parse(readFileSync(new URL('./fit-names.json', import.meta.url), 'utf8')))
  test(`${c.names.join('|')} in ${c.fit}`, () => assert.deepEqual(fitNames(c.names, c.fit), [c.head, c.tail]));
