import type { Bildcoin, Coinmenge, Coinvergleich, Standansicht } from '../api/typen.ts'
import { anzahl, datum } from '../ui/format.ts'

export interface Eingabezeile {
  symbol: string
  /** Leer heißt: nicht nachgesehen. */
  echt: number | null
  /** Aus einem Bild gelesen und nicht eindeutig. */
  unsicher: boolean
}

/** Die Daten schreiben einen Coin manchmal anders als die Eingabe; es ist trotzdem derselbe. */
export const gleicherCoin = (a: string, b: string) => a.toUpperCase() === b.toUpperCase()

/** Alle Coins, die laut Anwendung da sind, dahinter die selbst ergänzten. */
export const zeilen = (berechnet: readonly Coinmenge[], eingaben: readonly Eingabezeile[]): Eingabezeile[] => [
  ...berechnet.map((b) => ({ echt: null, unsicher: false, ...eingaben.find((e) => gleicherCoin(e.symbol, b.symbol)), symbol: b.symbol })),
  ...eingaben.filter((e) => berechnet.every((b) => !gleicherCoin(b.symbol, e.symbol))),
]

export const gesetzt = (eingaben: readonly Eingabezeile[], neu: Eingabezeile): Eingabezeile[] =>
  eingaben.some((e) => gleicherCoin(e.symbol, neu.symbol)) ? eingaben.map((e) => (gleicherCoin(e.symbol, neu.symbol) ? neu : e)) : [...eingaben, neu]

/** Was auf einem Bild steht, ersetzt die Felder dieser Coins; alles andere bleibt, wie es ist. */
export const ausBild = (eingaben: readonly Eingabezeile[], coins: readonly Bildcoin[]): Eingabezeile[] =>
  coins.reduce<Eingabezeile[]>((alle, c) => gesetzt(alle, { symbol: c.symbol, echt: c.menge, unsicher: c.unsicher }), [...eingaben])

export const mengen = (eingaben: readonly Eingabezeile[]): Coinmenge[] => eingaben.flatMap((e) => (e.echt === null ? [] : [{ symbol: e.symbol, menge: e.echt }]))

export const kuerzelAus = (text: string): string | null => {
  const k = text.trim().toUpperCase()
  return /^[A-Z0-9]{1,15}$/.test(k) ? k : null
}

export const ergebnistext = (s: Standansicht) => (s.abweichungen === 0 ? 'stimmt' : anzahl(s.abweichungen, 'Abweichung', 'Abweichungen'))

export const standtext = (s: Standansicht | undefined) => (s ? `Geprüft am ${datum(s.tag)}, ${ergebnistext(s)}` : 'Noch nicht geprüft')

export const geteilt = (coins: readonly Coinvergleich[]) => ({
  abweichend: coins.filter((c) => c.echt !== null && !c.stimmt),
  passend: coins.filter((c) => c.echt !== null && c.stimmt),
  offen: coins.filter((c) => c.echt === null),
})
