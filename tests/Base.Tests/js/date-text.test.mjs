// What a person types into a date field (DateText.js): every way of writing a day, two digits of a year, days that do not exist, and the pages of the calendar.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readDate, sixWeeks, yearPage, outside, YEARS } from './DateText.js';

const de = [['Januar', 'Februar', 'März', 'April', 'Mai', 'Juni', 'Juli', 'August', 'September', 'Oktober', 'November', 'Dezember'], ['Jan', 'Feb', 'Mär', 'Apr', 'Mai', 'Jun', 'Jul', 'Aug', 'Sep', 'Okt', 'Nov', 'Dez']];
const read = (text, more = {}) => { const r = readDate(text, { today: '2026-12-25', months: de, ...more }); return r.error ?? r.iso; };
const all = (rows, more) => { for (const [text, want] of rows) assert.equal(read(text, more), want, text); };

test('Every way of writing a day is read', () => {
  all([['24.12.2026', '2026-12-24'], ['24.12.26', '2026-12-24'], ['24.12.', '2026-12-24'], ['24.12', '2026-12-24'], ['24122026', '2026-12-24'], ['241226', '2026-12-24'], ['2026-12-24', '2026-12-24'], ['24 Dec 2026', '2026-12-24'],
    ['1.2.2027', '2027-02-01'], ['01.02.2027', '2027-02-01'], ['24,12,2026', '2026-12-24'], ['24,12', '2026-12-24'], ['24. 12. 2026', '2026-12-24'], ['24 12 2026', '2026-12-24'], ['  24.12.2026 ', '2026-12-24'], ['2026-2-3', '2026-02-03'],
    ['24. Dezember 2026', '2026-12-24'], ['24. Dez.', '2026-12-24'], ['Do, 24. Dez', '2026-12-24'], ['3 März 2027', '2027-03-03'], ['3 maerz', '2026-03-03'], ['3. Mrz', 'wrong'], ['1 May 2027', '2027-05-01'], ['24dec26', '2026-12-24'], ['', ''], ['   ', '']]);
});

test('What is no day is said and never guessed', () => {
  all([['morgen', 'wrong'], ['24', 'wrong'], ['1985', 'wrong'], ['24.12.202', 'wrong'], ['24.12.2', 'wrong'], ['12/24/2026', 'wrong'], ['24-12-2026', 'wrong'], ['2412202', 'wrong'], ['24.Foo.2026', 'wrong'], ['24 ju 2026', 'wrong'], ['1.1.2026 x', 'wrong'],
    ['24.13.2026', 'none'], ['0.1.2026', 'none'], ['32.1.2026', 'none'], ['20261224', 'none'], ['1.1.0026', 'none']]);
});

test('The 29th of February and the 31st of a short month', () => {
  all([['29.2.2028', '2028-02-29'], ['29.2.28', '2028-02-29'], ['29.2.2026', 'none'], ['29.2.', 'none'], ['29.2.2000', '2000-02-29'], ['29.2.1900', 'none'], ['30.2.2028', 'none'], ['31.4.2026', 'none'], ['31.6.', 'none'], ['31.9.26', 'none'], ['31.11.2026', 'none'], ['31.12.', '2026-12-31'], ['30.4.', '2026-04-30']]);
  assert.equal(read('29.2.', { today: '2028-01-05' }), '2028-02-29');
});

test('Two digits of a year are at most twenty years ahead and follow the limits of the field', () => {
  all([['1.1.46', '2046-01-01'], ['1.1.47', '1947-01-01'], ['1.1.85', '1985-01-01'], ['1.1.00', '2000-01-01'], ['1.1.99', '1999-01-01']]);
  all([['24.12.40', '1940-12-24'], ['24.12.24', '2024-12-24'], ['1.1.85', '1985-01-01'], ['31.12.26', 'late'], ['31.12.', 'late']], { max: '2026-12-25' });
  all([['1.1.60', '2060-01-01'], ['1.1.27', '2027-01-01'], ['1.1.26', 'early']], { min: '2026-12-25' });
  all([['1.1.90', '1990-01-01'], ['31.12.1984', 'early'], ['1.1.2001', 'late']], { min: '1985-01-01', max: '2000-12-31' });
  assert.equal(read('1.1.05', { today: '2090-06-01' }), '2105-01-01');
});

test('The turn of the year a text without a year is the year of today', () => {
  assert.equal(read('1.1.', { today: '2026-12-31' }), '2026-01-01');
  assert.equal(read('1.1.', { today: '2027-01-01' }), '2027-01-01');
  assert.equal(read('31.12.', { today: '2027-01-01' }), '2027-12-31');
});

test('Every month has six weeks and a page of years holds its year', () => {
  for (let y = 2025; y < 2029; y++) for (let m = 1; m <= 12; m++) {
    const days = sixWeeks(y, m), first = `${y}-${String(m).padStart(2, '0')}-01`;
    assert.equal(days.length, 42); assert.equal(new Date(days[0]).getUTCDay(), 1); assert.ok(days.indexOf(first) < 7 && days.includes(first));
  }
  assert.equal(sixWeeks(2027, 2)[0], '2027-02-01');                         // four weeks exactly
  for (const y of [1985, 2026, 2045]) assert.ok(yearPage(y) <= y && y < yearPage(y) + YEARS);
  assert.equal(outside('2026-11', '2026-12-05', ''), true); assert.equal(outside('2026-12', '2026-12-05', ''), false); assert.equal(outside('2027', '', '2026-12-31'), true); assert.equal(outside('2027', '', ''), false);
});
