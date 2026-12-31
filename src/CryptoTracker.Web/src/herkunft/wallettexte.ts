import type { Geldzeile, Vorgangsart, Walletzeile } from '../api/typen.ts'
import { zeitraum } from '../ui/format.ts'

const sonst: Record<Exclude<Vorgangsart, 'Transfer' | 'Uebergabe' | 'Tausch' | 'Umstellung'>, string> = {
  Kauf: 'Hier gekauft', Verkauf: 'Hier verkauft', Zahlung: 'Für einen Einkauf bezahlt', Zugang: 'Kostenlos erhalten', LaufendeEinkunft: 'Zinsen',
  Unbelegt: 'Ohne Beleg erhalten', Gebuehr: 'Gebühr', Geschenk: 'Verschenkt', Verloren: 'Verloren oder Verbleib offen', Unbekannt: 'Verbleib unbekannt', Fehltausch: 'Fehltausch',
}

/** Eine Zeile unter „Hinein“ oder „Heraus“. Die Person steht nur dabei, wenn es eine andere ist. */
export function zeilentext(z: Pick<Walletzeile, 'art' | 'walletname' | 'person' | 'symbol'>, hinein: boolean, person: string): string {
  switch (z.art) {
    case 'Transfer':
    case 'Uebergabe': {
      const wem = z.person === person ? z.walletname : `${z.walletname} (${z.person})`
      return hinein ? `Von ${wem}` : `An ${wem}`
    }
    case 'Tausch':
    case 'Umstellung': {
      const wort = z.art === 'Tausch' ? 'Getauscht' : 'Umgestellt'
      return hinein ? `${wort} aus ${z.symbol}` : `${wort} in ${z.symbol}`
    }
    default:
      return sonst[z.art]
  }
}

const anfangOderEnde: Partial<Record<Vorgangsart, string>> = { Kauf: 'Gekauft', Verkauf: 'Verkauft' }

/** Womit der Weg begann oder endete. */
export function endetext(z: Pick<Geldzeile, 'art'>): string {
  if (z.art === null) return 'Heute noch da'
  return anfangOderEnde[z.art] ?? zeilentext({ art: z.art, walletname: '', person: '', symbol: '' }, true, '')
}

export const buchungszeitraum = (buchungen: readonly { tag: string }[]): string => zeitraum(buchungen[0]!.tag, buchungen.at(-1)!.tag)
