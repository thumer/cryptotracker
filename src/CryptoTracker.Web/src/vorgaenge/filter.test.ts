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

test('Überweisungen umfassen auch solche für Einkäufe und mit offenem Verbleib', () => {
  for (const art of ['Transfer', 'Zahlung', 'Verloren'] as const) assert.equal(passt({ ...zeile([]), art }, { art: 'transfer' }), true)
  assert.equal(passt({ ...zeile([]), art: 'Verkauf' }, { art: 'transfer' }), false)
})

test('Die Suche findet Wörter aus dem Vermerk, egal in welcher Reihenfolge und Schreibung', () => {
  const z = { ...zeile([]), notiz: 'an Tauschbörse (Anna)', walletname: 'Binance', vonSymbol: 'USDT' } as Vorgangszeile
  assert.equal(passt(z, { art: 'alles', suche: 'usdt TAUSCH' }), true)
  assert.equal(passt(z, { art: 'alles', suche: 'tausch ledger' }), false)
})
