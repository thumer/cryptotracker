import type { Vorgangsart, Vorgangszeile } from '../api/typen.ts'

export const filterarten = ['wichtig', 'kauf', 'verkauf', 'tausch', 'transfer', 'alles'] as const
export type Filterart = (typeof filterarten)[number]

export const filtertext: Record<Filterart, string> = {
  wichtig: 'Wichtige', kauf: 'Käufe', verkauf: 'Verkäufe', tausch: 'Tausch', transfer: 'Transfers', alles: 'Alles',
}

const arten: Partial<Record<Filterart, Vorgangsart[]>> = {
  kauf: ['Kauf'],
  verkauf: ['Verkauf', 'Zahlung'],
  tausch: ['Tausch', 'Umstellung', 'Fehltausch'],
  transfer: ['Transfer', 'Uebergabe'],
}

/** Kostenlose Kleinstzugänge und Gebühren sind viele und selten gefragt; „Wichtige“ lässt sie weg. */
const nebensache: Vorgangsart[] = ['Zugang', 'Gebuehr']

export function passt(zeile: Vorgangszeile, filter: { person?: string; art: Filterart; coin?: string; jahr?: string; waehlbar?: boolean; blockchain?: boolean }): boolean {
  if (filter.person && zeile.person !== filter.person && zeile.nachPerson !== filter.person) return false
  if (filter.coin && zeile.vonSymbol !== filter.coin && zeile.nachSymbol !== filter.coin) return false
  if (filter.jahr && !zeile.tag.startsWith(filter.jahr)) return false
  if (filter.waehlbar && !zeile.waehlbar) return false
  if (filter.blockchain && zeile.links.length === 0) return false
  if (filter.art === 'alles') return true
  if (filter.art === 'wichtig') return !nebensache.includes(zeile.art)
  return arten[filter.art]?.includes(zeile.art) ?? true
}
