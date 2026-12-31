import assert from 'node:assert/strict'
import { test } from 'node:test'
import type { Faden, Flussbild, Station } from '../api/typen.ts'
import { kastenbreite, ohneWinzige, ordneAn } from './anordnung.ts'

const station = (id: string, spalte: number, symbol = 'ETH'): Station => ({
  id, spalte, art: 'Kauf', von: '2024-01-01', bis: '2024-01-01', wallet: 'boerse', walletname: 'Börse', person: 'Anna', symbol, menge: 1, einstand: 1, topf: 'Neubestand', vorgaenge: [id],
})
const faden = (einstand: number, ...ids: [string, string][]): Faden => ({
  einstand, topf: 'Neubestand', angeschafft: '2024-01-01',
  schritte: ids.map(([stationId, symbol]) => ({ stationId, art: 'Kauf', tag: '2024-01-01', vorgangId: stationId, wallet: 'boerse', walletname: 'Börse', person: 'Anna', symbol, menge: 1 })),
})

// Bitcoin wird zu Ethereum, dazu ein direkter Kauf und einer, der eine Spalte überspringt.
const bild: Flussbild = {
  stationen: [station('btc', 0, 'BTC'), station('frueh', 0), station('tausch', 1), station('eth', 1), station('heute', 2)],
  faeden: [
    faden(300, ['btc', 'BTC'], ['tausch', 'ETH'], ['heute', 'ETH']),
    faden(100, ['eth', 'ETH'], ['heute', 'ETH']),
    faden(100, ['frueh', 'ETH'], ['heute', 'ETH']),
  ],
}
const hoch = () => 80

test('Die Breite eines Fadens entspricht dem Anteil der eingesetzten Euro', () => {
  const { stuecke } = ordneAn(bild, 1000, hoch)
  const dicke = (i: number) => stuecke.find((s) => s.faden === i)!.dicke
  assert.equal(dicke(0), 3 * dicke(1))
  assert.equal(new Set(stuecke.filter((s) => s.faden === 0).map((s) => s.dicke)).size, 1)
})

test('Kästen überlappen einander nie', () => {
  const viele: Flussbild = {
    stationen: [...Array.from({ length: 6 }, (_, i) => station(`k${i}`, 0)), ...Array.from({ length: 5 }, (_, i) => station(`t${i}`, 1)), station('heute', 2)],
    faeden: Array.from({ length: 30 }, (_, i) => faden(i * 10, [`k${i % 6}`, 'ETH'], [`t${(i * 7) % 5}`, 'ETH'], ['heute', 'ETH'])),
  }
  for (const b of [bild, viele]) {
    const { kaesten } = ordneAn(b, 1000, hoch)
    for (const a of kaesten) for (const c of kaesten) if (a !== c && a.x === c.x) assert.ok(a.y + a.hoehe <= c.y + 0.01 || c.y + c.hoehe <= a.y + 0.01)
  }
})

test('Ein Faden, der eine Spalte überspringt, läuft an deren Kästen vorbei', () => {
  const { kaesten, stuecke } = ordneAn(bild, 1000, hoch)
  const vorbei = stuecke.find((s) => s.faden === 2)!
  const mitte = kaesten.filter((k) => k.station.spalte === 1)
  const y = vorbei.punkte.filter((p) => p.x === mitte[0]!.x || p.x === mitte[0]!.x + kastenbreite)
  assert.equal(y.length, 2)
  for (const p of y) for (const k of mitte) assert.ok(p.y < k.y || p.y > k.y + k.hoehe)
})

test('Fäden bleiben innerhalb der Kästen, an denen sie andocken', () => {
  const { kaesten, stuecke } = ordneAn(bild, 1000, hoch)
  for (const s of stuecke)
    for (const [punkt, rechts] of [[s.punkte[0]!, true], [s.punkte.at(-1)!, false]] as const) {
      const kasten = kaesten.find((k) => k.x + (rechts ? kastenbreite : 0) === punkt.x && punkt.y - s.dicke / 2 >= k.y && punkt.y + s.dicke / 2 <= k.y + k.hoehe)
      assert.ok(kasten)
    }
})

test('Der Wechsel des Coins steht am Stück vor dem Tausch', () => {
  const erstes = ordneAn(bild, 1000, hoch).stuecke.find((s) => s.faden === 0 && s.schritt === 0)!
  assert.deepEqual([erstes.vonSymbol, erstes.nachSymbol], ['BTC', 'ETH'])
})

test('Kostenlose Coins haben einen sichtbaren Faden', () => {
  const { stuecke } = ordneAn({ stationen: [station('a', 0), station('b', 1)], faeden: [faden(0, ['a', 'ETH'], ['b', 'ETH'])] }, 500, hoch)
  assert.ok(stuecke[0]!.dicke >= 2)
})

test('Winzige Wege fallen weg und nehmen ihre leeren Spalten mit', () => {
  const mitRest: Flussbild = {
    stationen: [station('rest', 0), station('weit', 1), station('kauf', 2), station('heute', 3)],
    faeden: [
      { ...faden(0.05, ['rest', 'ETH'], ['weit', 'ETH'], ['heute', 'ETH']), schritte: faden(0, ['rest', 'ETH'], ['weit', 'ETH'], ['heute', 'ETH']).schritte.map((s) => ({ ...s, menge: 0.0001 })) },
      faden(1000, ['kauf', 'ETH'], ['heute', 'ETH']),
    ],
  }
  const kurz = ohneWinzige(mitRest)
  assert.equal(kurz.weggelassen, 1)
  assert.deepEqual(kurz.bild.stationen.map((s) => [s.id, s.spalte]), [['kauf', 0], ['heute', 1]])
})

test('Kostenlose Coins bleiben im Bild, wenn sie einen merklichen Teil der Menge ausmachen', () => {
  const gemischt: Flussbild = { stationen: [station('a', 0), station('b', 0), station('heute', 1)], faeden: [faden(1000, ['a', 'ETH'], ['heute', 'ETH']), faden(0, ['b', 'ETH'], ['heute', 'ETH'])] }
  assert.equal(ohneWinzige(gemischt).weggelassen, 0)
})
