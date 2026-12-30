import type { Vorgangsart } from '../api/typen.ts'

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
