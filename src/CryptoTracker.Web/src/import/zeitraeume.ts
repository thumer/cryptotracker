import type { Abdeckung, Luecke, Walletabdeckung, Zeitraum } from '../api/typen.ts'

const tag = 86_400_000
const alsZahl = (datum: string) => Date.parse(`${datum}T00:00:00Z`)

/** Der Bogen über alle Wallets: ganze Jahre, damit die Beschriftung passt. */
export function achse(a: Pick<Abdeckung, 'beginn' | 'heute'>): { von: string; bis: string; jahre: number[] } {
  const [erstes, letztes] = [Number((a.beginn ?? a.heute).slice(0, 4)), Number(a.heute.slice(0, 4))]
  return { von: `${erstes}-01-01`, bis: `${letztes}-12-31`, jahre: Array.from({ length: letztes - erstes + 1 }, (_, i) => erstes + i) }
}

/** Lage eines Zeitraums auf dem Bogen in Prozent; der letzte Tag zählt mit. */
export function lage(z: Zeitraum, bogen: Zeitraum): { left: number; width: number } {
  const [anfang, laenge] = [alsZahl(bogen.von), alsZahl(bogen.bis) + tag - alsZahl(bogen.von)]
  return { left: ((alsZahl(z.von) - anfang) / laenge) * 100, width: ((alsZahl(z.bis) + tag - alsZahl(z.von)) / laenge) * 100 }
}

/** "2024-02-01" → letzter Tag des Monats. */
export const monatsende = (monat: string) => new Date(Date.UTC(Number(monat.slice(0, 4)), Number(monat.slice(5, 7)), 0)).toISOString().slice(0, 10)

export type Lagewort = 'vollstaendig' | 'luecken' | 'leer' | 'ohneListe'

export const lagewort = (w: Walletabdeckung): Lagewort =>
  w.ohneListe ? 'ohneListe' : w.beginn === null ? 'leer' : w.luecken.length === 0 ? 'vollstaendig' : 'luecken'

/** Reicht die Lücke bis heute, fehlt einfach das Neueste. */
export const bisHeute = (l: Luecke, heute: string) => l.bis === heute
