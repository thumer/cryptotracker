import type { Erklaerungsbedarf, Jahresergebnis } from '../api/typen.ts'

export const bedarfText: Record<Erklaerungsbedarf, string> = {
  Nichts: 'Nichts zu erklären',
  Kleinbetrag: 'Unter der Freigrenze',
  NurVerlust: 'Nur Verlust',
  Unklar: 'Kurse fehlen',
  Erklaeren: 'Zu erklären',
}

/** Gewinne minus Verluste, wie sie in den Kennzahlen stehen. */
export const saldo = (e: Jahresergebnis) => e.kz171 + e.kz172 + e.kz173 + e.kz174 - e.kz175 - e.kz176

export const kennzahlen = (e: Jahresergebnis) => [
  { zeile: 'Laufende Einkünfte', mit: { nr: 171, betrag: e.kz171 }, ohne: { nr: 172, betrag: e.kz172 } },
  { zeile: 'Gewinne', mit: { nr: 173, betrag: e.kz173 }, ohne: { nr: 174, betrag: e.kz174 } },
  { zeile: 'Verluste', mit: { nr: 175, betrag: e.kz175 }, ohne: { nr: 176, betrag: e.kz176 } },
]
