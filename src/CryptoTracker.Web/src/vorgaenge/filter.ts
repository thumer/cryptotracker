import type { Vorgangsart, Vorgangszeile } from '../api/typen.ts'
import { artMitZweck } from './texte.ts'

export const filterarten = ['wichtig', 'kauf', 'verkauf', 'tausch', 'transfer', 'alles'] as const
export type Filterart = (typeof filterarten)[number]

export const filtertext: Record<Filterart, string> = {
  wichtig: 'Wichtige', kauf: 'Käufe', verkauf: 'Verkäufe', tausch: 'Tausch', transfer: 'Überweisungen', alles: 'Alles',
}

const arten: Partial<Record<Filterart, Vorgangsart[]>> = {
  kauf: ['Kauf'],
  verkauf: ['Verkauf', 'Zahlung'],
  tausch: ['Tausch', 'Umstellung', 'Fehltausch'],
  transfer: ['Transfer', 'Uebergabe', 'Zahlung', 'Geschenk', 'Verloren', 'Unbekannt'],
}

/** Kostenlose Kleinstzugänge und Gebühren sind viele und selten gefragt; „Wichtige“ lässt sie weg. */
const nebensache: Vorgangsart[] = ['Zugang', 'Gebuehr']

/** Alle Wörter müssen vorkommen, egal wo: im Vermerk, im Namen des Wallets oder beim Coin. */
function gefunden(z: Vorgangszeile, suche: string): boolean {
  const text = [z.notiz, z.walletname, z.nachWalletname, z.person, z.nachPerson, z.vonSymbol, z.nachSymbol, artMitZweck(z.art)].filter(Boolean).join(' ').toLowerCase()
  return suche.toLowerCase().split(/\s+/).every((wort) => text.includes(wort))
}

export function passt(zeile: Vorgangszeile, filter: { person?: string; art: Filterart; coin?: string; jahr?: string; waehlbar?: boolean; blockchain?: boolean; suche?: string }): boolean {
  if (filter.person && zeile.person !== filter.person && zeile.nachPerson !== filter.person) return false
  if (filter.coin && zeile.vonSymbol !== filter.coin && zeile.nachSymbol !== filter.coin) return false
  if (filter.jahr && !zeile.tag.startsWith(filter.jahr)) return false
  if (filter.waehlbar && !zeile.waehlbar) return false
  if (filter.blockchain && zeile.links.length === 0) return false
  if (filter.suche && !gefunden(zeile, filter.suche)) return false
  if (filter.art === 'alles') return true
  if (filter.art === 'wichtig') return !nebensache.includes(zeile.art)
  return arten[filter.art]?.includes(zeile.art) ?? true
}
