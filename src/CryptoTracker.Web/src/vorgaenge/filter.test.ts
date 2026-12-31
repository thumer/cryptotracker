import assert from 'node:assert/strict'
import test from 'node:test'
import type { Vorgangszeile } from '../api/typen.ts'
import { passt } from './filter.ts'

const zeile = (links: Vorgangszeile['links']) => ({ art: 'Transfer', tag: '2024-01-01', person: 'Anna', links }) as Vorgangszeile

test('Der Filter „mit Link zur Blockchain“ lässt nur Vorgänge mit Link durch', () => {
  const mit = zeile([{ explorer: 'Etherscan', adresse: 'https://etherscan.io/tx/0x0', seite: null }])
  assert.equal(passt(mit, { art: 'alles', blockchain: true }), true)
  assert.equal(passt(zeile([]), { art: 'alles', blockchain: true }), false)
  assert.equal(passt(zeile([]), { art: 'alles' }), true)
})
