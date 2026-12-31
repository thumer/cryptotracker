import assert from 'node:assert/strict'
import { test } from 'node:test'
import type { Coin, Platz } from '../api/typen.ts'
import { nachWallet } from './gruppen.ts'

const platz = (wallet: string, menge: number, wert: number | null, topf: Platz['topf'] = 'Neubestand'): Platz =>
  ({ wallet, walletname: wallet.toUpperCase(), topf, menge, posten: 1, kosten: 0, einstand: 0, wert, steuer: 0 })
const coin = (symbol: string, ...plaetze: Platz[]): Coin => ({ symbol, menge: 0, kurs: null, wert: null, einstand: 0, plaetze })

test('jeder Platz kommt genau einmal vor und die Summen bleiben gleich', () => {
  const coins = [coin('BTC', platz('a', 1, 100), platz('b', 2, 200)), coin('ETH', platz('a', 3, 50, 'Altbestand'), platz('a', 1, 2))]
  const wallets = nachWallet(coins)
  assert.deepEqual(wallets.map((w) => [w.walletname, w.wert, w.coins]), [['B', 200, 1], ['A', 152, 2]])
  // Der kleine Neubestand bleibt beim großen Altbestand desselben Coins.
  assert.deepEqual(wallets[1]!.plaetze.map((p) => [p.symbol, p.platz.topf]), [['BTC', 'Neubestand'], ['ETH', 'Altbestand'], ['ETH', 'Neubestand']])
  assert.deepEqual(wallets[1]!.reste, [])
})

test('Reste und Coins ohne Kurs stehen eigens', () => {
  const [a, b] = nachWallet([coin('BTC', platz('a', 1, 100)), coin('XYZ', platz('a', 9, null), platz('b', 4, null)), coin('LTC', platz('a', 1, 4.99))])
  assert.deepEqual(a!.reste.map((p) => p.symbol), ['LTC', 'XYZ'])
  assert.deepEqual(a!.ohneKurs, ['XYZ'])
  assert.equal(a!.wert, 104.99)
  assert.equal(b!.wert, null)
})
