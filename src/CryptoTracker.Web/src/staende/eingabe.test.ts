import assert from 'node:assert/strict'
import { test } from 'node:test'
import type { Standansicht } from '../api/typen.ts'
import { ausBild, geteilt, kuerzelAus, mengen, standtext, zeilen } from './eingabe.ts'

test('Aus einem Bild kommen nur die erkannten Coins, andere Eingaben bleiben', () => {
  const eingaben = ausBild([{ symbol: 'BTC', echt: 1, unsicher: false }, { symbol: 'ETH', echt: 2, unsicher: false }], [{ symbol: 'ETH', menge: 2.5, unsicher: true }, { symbol: 'DOT', menge: 3, unsicher: false }])
  assert.deepEqual(mengen(eingaben), [{ symbol: 'BTC', menge: 1 }, { symbol: 'ETH', menge: 2.5 }, { symbol: 'DOT', menge: 3 }])
  assert.equal(eingaben[1]?.unsicher, true)
})

test('Coins laut Anwendung stehen immer da, leere zählen nicht als geprüft, null schon', () => {
  const alle = zeilen([{ symbol: 'ADA', menge: 5 }, { symbol: 'BTC', menge: 1 }], [{ symbol: 'DOT', echt: 3, unsicher: false }, { symbol: 'BTC', echt: 0, unsicher: false }])
  assert.deepEqual(alle.map((z) => z.symbol), ['ADA', 'BTC', 'DOT'])
  assert.deepEqual(mengen(alle), [{ symbol: 'BTC', menge: 0 }, { symbol: 'DOT', menge: 3 }])
})

test('Eine andere Schreibweise ist kein zweiter Coin', () => {
  const eingaben = ausBild([{ symbol: 'MiniCoin', echt: 1, unsicher: false }], [{ symbol: 'MINICOIN', menge: 7, unsicher: false }])
  assert.deepEqual(zeilen([{ symbol: 'MiniCoin', menge: 5 }], eingaben), [{ symbol: 'MiniCoin', echt: 7, unsicher: false }])
})

test('Text und Aufteilung eines Stands', () => {
  const c = (symbol: string, echt: number | null, stimmt: boolean) => ({ symbol, echt, berechnet: 1, stimmt, unterschied: 0 })
  const stand: Standansicht = { id: 'a', tag: '2026-12-30', zeit: '2026-12-30T17:00:00Z', quelle: 'Eingetragen', notiz: null, abweichungen: 1, coins: [c('A', 2, false), c('B', 1, true), c('C', null, false)] }
  assert.equal(standtext(stand), 'Geprüft am 30.12.2026, 1 Abweichung')
  assert.equal(standtext({ ...stand, abweichungen: 0 }), 'Geprüft am 30.12.2026, stimmt')
  assert.equal(standtext(undefined), 'Noch nicht geprüft')
  assert.deepEqual(Object.values(geteilt(stand.coins)).map((l) => l.map((x) => x.symbol)), [['A'], ['B'], ['C']])
})

test('Kürzel werden groß geschrieben, anderes wird abgelehnt', () => {
  assert.equal(kuerzelAus(' iota '), 'IOTA')
  assert.equal(kuerzelAus('zwei worte'), null)
  assert.equal(kuerzelAus(''), null)
})
