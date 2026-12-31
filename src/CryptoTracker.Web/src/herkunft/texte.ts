import type { Station, StationArt } from '../api/typen.ts'

const einzeln: Record<StationArt, string> = {
  Kauf: 'Gekauft', Zugang: 'Kostenlos erhalten', Unbelegt: 'Ohne Beleg', Tausch: 'Getauscht', Transfer: 'Überweisung',
  Uebergabe: 'Überweisung', Heute: 'Heute', Verkauf: 'Verkauft', Zahlung: 'Überweisung', Abgang: 'Weggegangen',
}
const mehrere: Partial<Record<StationArt, string>> = {
  Kauf: 'Käufe', Zugang: 'kostenlose Zugänge', Unbelegt: 'Zugänge ohne Beleg', Tausch: 'Tausche', Transfer: 'Überweisungen', Uebergabe: 'Überweisungen', Zahlung: 'Überweisungen',
}

export const artTitel = (art: StationArt) => einzeln[art]

/** Wofür eine Überweisung war; steht klein unter dem Titel. */
export const artZweck = (art: StationArt, person: string): string | null =>
  art === 'Transfer' ? 'Eigenes Wallet' : art === 'Uebergabe' ? `An ${person}` : art === 'Zahlung' ? 'Einkauf' : null

export function stationTitel(station: Station): string {
  const n = station.vorgaenge.length
  const wort = mehrere[station.art]
  return n > 1 && wort ? `${n} ${wort}` : artTitel(station.art)
}
