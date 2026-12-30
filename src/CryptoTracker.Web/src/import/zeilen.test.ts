import assert from 'node:assert/strict'
import { test } from 'node:test'
import type { Vorschauzeile, Zeilenzustand } from '../api/typen.ts'
import { nachGrund, umgeschaltet, vorauswahl } from './zeilen.ts'

const zeile = (nr: number, zustand: Zeilenzustand, grund: string | null = null): Vorschauzeile =>
  ({ nr, zeit: '2026-01-01T00:00:00Z', datei: 'a.csv', zustand, grund, fund: { handel: null, bewegung: null } })

test('Vorgewählt ist nur, was sicher neu ist', () => {
  assert.deepEqual([...vorauswahl([zeile(0, 'Neu'), zeile(1, 'Pruefen'), zeile(2, 'Vorhanden'), zeile(3, 'Ausgelassen'), zeile(4, 'Neu')])], [0, 4])
})

test('Umschalten lässt die übrige Auswahl stehen', () => {
  const vorher = new Set([1, 2])
  assert.deepEqual([...umgeschaltet(vorher, [2, 3], true)], [1, 2, 3])
  assert.deepEqual([...umgeschaltet(vorher, [2, 3], false)], [1])
  assert.deepEqual([...vorher], [1, 2])
})

test('Gleiche Gründe stehen zusammen, der häufigste zuerst', () => {
  assert.deepEqual(nachGrund([zeile(0, 'Ausgelassen', 'a'), zeile(1, 'Ausgelassen', 'b'), zeile(2, 'Ausgelassen', 'b')]), [['b', 2], ['a', 1]])
})
