import type { OhneWahl, Vorgangsart } from '../api/typen.ts'

export const artText: Record<Vorgangsart, string> = {
  Kauf: 'Kauf',
  Verkauf: 'Verkauf',
  Zahlung: 'Überweisung',
  Tausch: 'Tausch',
  Umstellung: 'Umstellung',
  Transfer: 'Überweisung',
  Uebergabe: 'Überweisung',
  Zugang: 'Kostenlos erhalten',
  LaufendeEinkunft: 'Zinsen',
  Unbelegt: 'Zugang ohne Beleg',
  Gebuehr: 'Gebühr',
  Geschenk: 'Überweisung',
  Verloren: 'Überweisung',
  Unbekannt: 'Überweisung',
  Fehltausch: 'Fehltausch',
}

/** Wofür eine Überweisung war. Für Bestand und Steuer zählt das, auf einen Blick aber ist alles eine Überweisung. */
export const zweckText: Partial<Record<Vorgangsart, string>> = {
  Transfer: 'Eigenes Wallet',
  Uebergabe: 'Übergabe',
  Zahlung: 'Einkauf',
  Geschenk: 'Geschenk',
  Verloren: 'Verloren oder Verbleib offen',
  Unbekannt: 'Verbleib unbekannt',
}

/** „Überweisung (Einkauf)“ für eine Zeile Text. */
export const artMitZweck = (art: Vorgangsart): string => (zweckText[art] ? `${artText[art]} (${zweckText[art]})` : artText[art])

/** Was eine Überweisung für die Steuer bedeutet. Der Name allein verrät das nicht. */
export const steuerText: Partial<Record<Vorgangsart, string>> = {
  Transfer: 'Die Coins liegen danach in einem eigenen Wallet. Für die Steuer zählt das nicht.',
  Zahlung: 'Die Coins wurden überwiesen, um etwas zu kaufen. Für die Steuer zählt das wie ein Verkauf.',
  Verloren: 'Die Coins sind weg, oder es ist nicht erfasst, was danach mit ihnen geschah. Ein Verlust ist dafür nicht angesetzt.',
}

/** Warum die Auswahl der Coins fehlt; ohne diesen Satz sucht man den Knopf vergeblich. */
export const ohneWahlText = (grund: OhneWahl, symbol: string, wallet: string): string => ({
  AllesWeg: `Hier ging alles weg, was an ${symbol} auf ${wallet} lag.`,
  EinZugang: `Alle ${symbol} auf ${wallet} stammten aus einem einzigen Zugang.`,
  NichtsErfasst: `Auf ${wallet} waren damals keine ${symbol} erfasst.`,
})[grund]
