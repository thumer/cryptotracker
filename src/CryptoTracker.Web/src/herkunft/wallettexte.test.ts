import assert from 'node:assert/strict'
import { test } from 'node:test'
import { buchungszeitraum, endetext, zeilentext } from './wallettexte.ts'

test('Eine Überweisung nennt die andere Person nur, wenn es eine andere ist', () => {
  const z = { art: 'Transfer', walletname: 'Ledger', person: 'Anna', symbol: null } as const
  assert.equal(zeilentext(z, true, 'Anna'), 'Von Ledger')
  assert.equal(zeilentext({ ...z, art: 'Uebergabe' }, false, 'Bert'), 'An Ledger (Anna)')
})

test('Ein Tausch nennt den anderen Coin', () => {
  const z = { art: 'Tausch', walletname: null, person: null, symbol: 'ETH' } as const
  assert.equal(zeilentext(z, true, 'Anna'), 'Getauscht aus ETH')
  assert.equal(zeilentext(z, false, 'Anna'), 'Getauscht in ETH')
})

test('Anfang und Ende heißen auch ohne Art verständlich', () => {
  assert.equal(endetext({ art: null }), 'Heute noch da')
  assert.equal(endetext({ art: 'Verkauf' }), 'Verkauft')
  assert.equal(endetext({ art: 'Verloren' }), 'Verloren oder Verbleib offen')
})

test('Der Zeitraum reicht von der ersten bis zur letzten Buchung', () => {
  assert.equal(buchungszeitraum([{ tag: '2024-01-02' }]), '02.01.2024')
  assert.equal(buchungszeitraum([{ tag: '2024-01-02' }, { tag: '2024-03-04' }]), '02.01.2024 – 04.03.2024')
})
