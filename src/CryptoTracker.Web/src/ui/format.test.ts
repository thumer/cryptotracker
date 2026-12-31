import assert from 'node:assert/strict'
import { test } from 'node:test'
import { kursEuro, kursZahl } from './format.ts'

test('Ein winziger Kurs wird nicht zu null', () => {
  assert.equal(kursZahl(0.00000000020954975), '0,0000000002095')
  assert.equal(kursEuro(0.00000000020954975), '0,0000000002095 €')
  assert.equal(kursEuro(0.0039882792), '0,00398828 €')
})

test('Übliche Kurse bleiben, wie sie waren', () => {
  assert.equal(kursZahl(50123.45), '50.123,45')
  assert.equal(kursZahl(0), '0')
  assert.equal(kursEuro(0), '0,00 €')
  assert.equal(kursEuro(1.5), '1,50 €')
})
