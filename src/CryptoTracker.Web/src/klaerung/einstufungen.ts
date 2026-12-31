import type { Einstufung } from '../api/typen.ts'

export const einstufungen: Record<Einstufung, string> = {
  Zahlung: 'Für einen Einkauf', Geschenk: 'Verschenkt', Verloren: 'Verloren (auch durch Handeln) oder Verbleib offen', Gebuehr: 'Netzwerkgebühr', Unbekannt: 'Weiß ich nicht mehr',
  OhneKosten: 'Staking, Airdrop oder Fork', LaufendeEinkunft: 'Zinsen', Unbelegt: 'Weiß ich nicht mehr', Ignorieren: 'Zählt nicht',
}

export const moeglich = (eingang: boolean): Einstufung[] => (eingang ? ['OhneKosten', 'LaufendeEinkunft', 'Unbelegt'] : ['Zahlung', 'Geschenk', 'Gebuehr', 'Verloren', 'Unbekannt'])

/** Woher etwas kam oder wohin es ging: ein eigenes Wallet oder etwas anderes. */
export const verwendungen = (eingang: boolean, eigene: { name: string; anzeige: string; person: string }[]) => [
  { wert: '', text: 'Bitte wählen' },
  ...moeglich(eingang).map((e) => ({ wert: e as string, text: einstufungen[e] })),
  ...eigene.map((w) => ({ wert: `w:${w.name}`, text: `${eingang ? 'Von' : 'An'} ${w.anzeige} (${w.person})` })),
]

export const ausWahl = (wahl: string): { einstufung?: Einstufung; gegenwallet?: string } =>
  wahl.startsWith('w:') ? { gegenwallet: wahl.slice(2) } : { einstufung: wahl as Einstufung }
