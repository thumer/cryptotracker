import assert from 'node:assert/strict'
import { test } from 'node:test'
import type { Postenwahl } from '../api/typen.ts'
import { zahlAus } from '../ui/zahl.ts'
import { dieselbe, fuelle, nurDieser, offen, teile, trenneReste } from './auswahl.ts'

const posten = (id: string, menge: number): Postenwahl => ({
  id, menge, topf: 'Neubestand', angeschafft: '2024-01-01', gewaehlt: 0, standard: 0, kosten: 0, einstand: 0,
  herkunft: { art: 'Kauf', tag: '2024-01-01', walletname: 'Börse', symbole: ['ETH'] },
})

test('Zahl: österreichische Schreibweise und aus einer Börse eingefügt', () => {
  const faelle: [string, number | null][] = [
    ['0,5', 0.5], ['0.5', 0.5], ['1.234,56', 1234.56], ['1.234', 1234], ['0.306', 0.306], ['12.3456', 12.3456], ['1234.567', 1234.567],
    ['1.234.567', 1234567], [',5', 0.5], ['45.000 €', 45000], ['', null], ['abc', null], ['-1', null], ['1,2,3', null],
  ]
  for (const [text, wert] of faelle) assert.equal(zahlAus(text), wert, text)
})

test('Offen: ein Rechenrest zählt als verteilt', () => {
  assert.equal(offen({ a: 0.1, b: 0.2 }, 0.3), 0)
  assert.equal(offen({ a: 1.5 }, 1), -0.5)
})

test('Füllen: nimmt nur, was noch fehlt und was da ist', () => {
  assert.deepEqual(fuelle({ a: 0.5 }, posten('b', 5), 2), { a: 0.5, b: 1.5 })
  assert.deepEqual(fuelle({ a: 0.5 }, posten('b', 1), 2), { a: 0.5, b: 1 })
})

test('Nur dieser: kürzt die anderen, bis die Menge wieder stimmt', () => {
  const alle = [posten('a', 1), posten('b', 1), posten('c', 1.5)]
  assert.deepEqual(nurDieser({ a: 1, b: 1 }, alle[2]!, alle, 2), { c: 1.5, a: 0.5 })
})

test('Vergleich und Teile: null heißt nicht gewählt', () => {
  assert.ok(dieselbe({ a: 1, b: 0 }, { a: 1 }))
  assert.ok(!dieselbe({ a: 1 }, { b: 1 }))
  assert.deepEqual(teile({ a: 1, b: 0 }), [{ postenId: 'a', menge: 1 }])
})

test('Reste: stehen zugeklappt, außer es geht etwas daraus', () => {
  const alle = [posten('gross', 10), posten('r1', 0.001), posten('r2', 0.001), posten('r3', 0.001), posten('r4', 0.001)]
  assert.deepEqual(trenneReste(alle, { r1: 0.001 }, 5).sichtbar.map((p) => p.id), ['gross', 'r1'])
  assert.equal(trenneReste(alle.slice(0, 3), {}, 5).reste.length, 0)
})
