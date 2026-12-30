import type { Station, StationArt } from '../api/typen.ts'

const einzeln: Record<StationArt, string> = {
  Kauf: 'Gekauft', Zugang: 'Kostenlos erhalten', Unbelegt: 'Ohne Beleg', Tausch: 'Getauscht', Transfer: 'Verschoben',
  Uebergabe: 'Übergeben', Heute: 'Heute', Verkauf: 'Verkauft', Zahlung: 'Bezahlt', Abgang: 'Weggegangen',
}
const mehrere: Partial<Record<StationArt, string>> = {
  Kauf: 'Käufe', Zugang: 'kostenlose Zugänge', Unbelegt: 'Zugänge ohne Beleg', Tausch: 'Tausche', Transfer: 'Transfers', Uebergabe: 'Übergaben',
}

export const artTitel = (art: StationArt, person: string) => (art === 'Uebergabe' ? `An ${person}` : einzeln[art])

export function stationTitel(station: Station): string {
  const n = station.vorgaenge.length
  const wort = mehrere[station.art]
  return n > 1 && wort ? `${n} ${wort}` : artTitel(station.art, station.person)
}
