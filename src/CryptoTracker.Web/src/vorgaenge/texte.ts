import type { OhneWahl, Vorgangsart } from '../api/typen.ts'

export const artText: Record<Vorgangsart, string> = {
  Kauf: 'Kauf',
  Verkauf: 'Verkauf',
  Zahlung: 'Bezahlt',
  Tausch: 'Tausch',
  Umstellung: 'Umstellung',
  Transfer: 'Transfer',
  Uebergabe: 'Übergabe',
  Zugang: 'Kostenlos erhalten',
  LaufendeEinkunft: 'Zinsen',
  Unbelegt: 'Zugang ohne Beleg',
  Gebuehr: 'Gebühr',
  Geschenk: 'Geschenk',
  Verloren: 'Verloren',
  Unbekannt: 'Verbleib unbekannt',
  Fehltausch: 'Fehltausch',
}

/** Warum die Auswahl der Coins fehlt; ohne diesen Satz sucht man den Knopf vergeblich. */
export const ohneWahlText = (grund: OhneWahl, symbol: string, wallet: string): string => ({
  AllesWeg: `Hier ging alles weg, was an ${symbol} auf ${wallet} lag.`,
  EinZugang: `Alle ${symbol} auf ${wallet} stammten aus einem einzigen Zugang.`,
  NichtsErfasst: `Auf ${wallet} waren damals keine ${symbol} erfasst.`,
})[grund]
