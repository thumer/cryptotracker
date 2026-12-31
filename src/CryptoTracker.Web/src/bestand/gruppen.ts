import type { Coin, Platz } from '../api/typen.ts'

/** Darunter ist ein Coin kein Bestand, sondern ein Rest; er steht zugeklappt am Ende. */
export const kleinBis = 5

export interface Walletplatz {
  symbol: string
  platz: Platz
}

export interface Walletbestand {
  wallet: string
  walletname: string
  /** Leer, wenn für keinen Coin darin ein Kurs da ist. */
  wert: number | null
  /** Coins, die im Wert nicht enthalten sind. */
  ohneKurs: string[]
  coins: number
  plaetze: Walletplatz[]
  reste: Walletplatz[]
}

/** Dieselben Plätze wie je Coin, nur nach dem Ort sortiert, an dem sie liegen. Das Wertvollste steht oben. */
export function nachWallet(coins: readonly Coin[]): Walletbestand[] {
  const orte = new Map<string, Walletplatz[]>()
  for (const coin of coins)
    for (const platz of coin.plaetze) orte.set(platz.wallet, [...(orte.get(platz.wallet) ?? []), { symbol: coin.symbol, platz }])

  return [...orte]
    .map(([wallet, alle]) => {
      // Alt- und Neubestand eines Coins zählen zusammen; sonst stünde ein Teil oben und der andere bei den Resten.
      const jeCoin = new Map<string, number>()
      for (const { symbol, platz } of alle) jeCoin.set(symbol, (jeCoin.get(symbol) ?? 0) + (platz.wert ?? 0))
      const wertvoll = (p: Walletplatz) => jeCoin.get(p.symbol)! >= kleinBis
      const sortiert = [...alle].sort((a, b) => jeCoin.get(b.symbol)! - jeCoin.get(a.symbol)! || a.symbol.localeCompare(b.symbol) || b.platz.menge - a.platz.menge)
      const bewertet = alle.filter((p) => p.platz.wert !== null)
      return {
        wallet,
        walletname: alle[0]!.platz.walletname,
        wert: bewertet.length === 0 ? null : bewertet.reduce((summe, p) => summe + p.platz.wert!, 0),
        ohneKurs: [...new Set(alle.filter((p) => p.platz.wert === null).map((p) => p.symbol))].sort(),
        coins: jeCoin.size,
        plaetze: sortiert.filter(wertvoll),
        reste: sortiert.filter((p) => !wertvoll(p)),
      }
    })
    .sort((a, b) => (b.wert ?? 0) - (a.wert ?? 0) || a.walletname.localeCompare(b.walletname))
}
