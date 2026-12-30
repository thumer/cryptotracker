import { QueryClient, queryOptions } from '@tanstack/react-query'
import type {
  Bestand, Herkunft, Jahr, Jahreszeile, Klaerung, Plan, Planauftrag, Sicherung, Stand, Topf, Vorgangszeile, Vormerkungsansicht, Wirkung, Zuordnung, Zuordnungseingabe,
} from './typen.ts'

/** Eine Ablehnung mit einem Satz vom Server, der sagt, was zu tun ist. */
export class Abgelehnt extends Error {}

async function frage(pfad: string, init: RequestInit): Promise<Response> {
  let antwort: Response
  try {
    antwort = await fetch(`/api${pfad}`, init)
  } catch (fehler) {
    if (fehler instanceof DOMException && fehler.name === 'AbortError') throw fehler
    throw new Error('Die Anwendung ist nicht erreichbar. Läuft sie noch auf diesem Rechner?', { cause: fehler })
  }
  if (antwort.status === 404) throw new Error('Das wurde nicht gefunden. Vielleicht haben sich die Daten geändert.')
  if (antwort.status === 400) throw new Abgelehnt(((await antwort.json()) as { title?: string }).title ?? 'Diese Eingabe passt nicht.')
  if (!antwort.ok) throw new Error('Das hat nicht geklappt. Bitte die Seite neu laden.')
  return antwort
}

const hole = async <T>(pfad: string, signal: AbortSignal) => (await (await frage(pfad, { headers: { Accept: 'application/json' }, signal })).json()) as T

/** Der eigene Kopf zeigt dem Server, dass die Anfrage aus dieser Oberfläche kommt. */
const sende = (methode: 'POST' | 'PUT' | 'DELETE', pfad: string, inhalt?: unknown, signal?: AbortSignal) =>
  frage(pfad, {
    method: methode, headers: { Accept: 'application/json', 'Content-Type': 'application/json', 'X-Cryptotracker': '1' },
    ...(inhalt === undefined ? {} : { body: JSON.stringify(inhalt) }), ...(signal ? { signal } : {}),
  })

export const queryClient = new QueryClient({ defaultOptions: { queries: { staleTime: 60_000, retry: false } } })

export const standAbfrage = queryOptions({ queryKey: ['stand'], queryFn: ({ signal }) => hole<Stand>('/stand', signal) })
export const bestandAbfrage = queryOptions({ queryKey: ['bestand'], queryFn: ({ signal }) => hole<Bestand>('/bestand', signal) })
export const vorgaengeAbfrage = queryOptions({ queryKey: ['vorgaenge'], queryFn: ({ signal }) => hole<Vorgangszeile[]>('/vorgaenge', signal) })
export const klaerungAbfrage = queryOptions({ queryKey: ['klaerung'], queryFn: ({ signal }) => hole<Klaerung>('/klaerung', signal) })

export interface Bestandsziel {
  wallet: string
  symbol: string
  topf?: Topf
}

export const herkunftBestandAbfrage = (ziel: Bestandsziel) =>
  queryOptions({
    queryKey: ['herkunft', 'bestand', ziel],
    queryFn: ({ signal }) => {
      const suche = new URLSearchParams({ wallet: ziel.wallet, symbol: ziel.symbol, ...(ziel.topf ? { topf: ziel.topf } : {}) })
      return hole<Herkunft>(`/herkunft/bestand?${suche}`, signal)
    },
  })

export const herkunftVorgangAbfrage = (id: string) =>
  queryOptions({ queryKey: ['herkunft', 'vorgang', id], queryFn: ({ signal }) => hole<Herkunft>(`/herkunft/vorgang/${encodeURIComponent(id)}`, signal) })

const zuordnungPfad = (id: string) => `/zuordnung/${encodeURIComponent(id)}`

export const zuordnungAbfrage = (id: string) =>
  queryOptions({ queryKey: ['zuordnung', id], queryFn: ({ signal }) => hole<Zuordnung>(zuordnungPfad(id), signal) })

/** Rechnet die Auswahl durch, ohne sie zu speichern. */
export const wirkungAbfrage = (id: string, eingabe: Zuordnungseingabe) =>
  queryOptions({
    queryKey: ['zuordnung', id, 'wirkung', eingabe.teile],
    queryFn: async ({ signal }) => (await (await sende('POST', `${zuordnungPfad(id)}/probe`, eingabe, signal)).json()) as Wirkung,
  })

export const planAbfrage = (auftrag: Planauftrag) =>
  queryOptions({
    queryKey: ['planung', auftrag],
    queryFn: async ({ signal }) => (await (await sende('POST', '/planung/rechnen', auftrag, signal)).json()) as Plan,
  })

export const vormerkungenAbfrage = queryOptions({
  queryKey: ['vormerkungen'],
  queryFn: ({ signal }) => hole<Vormerkungsansicht[]>('/planung/vormerkungen', signal),
})

const jahrPfad = (person: string, jahr: number) => `/finanzamt/${encodeURIComponent(person)}/${jahr}`

export const jahreAbfrage = queryOptions({ queryKey: ['finanzamt'], queryFn: ({ signal }) => hole<Jahreszeile[]>('/finanzamt', signal) })
export const jahrAbfrage = (person: string, jahr: number) =>
  queryOptions({ queryKey: ['finanzamt', person, jahr], queryFn: ({ signal }) => hole<Jahr>(jahrPfad(person, jahr), signal) })

/** Adresse zum Herunterladen; ohne Fassung kommt die gültige oder ein Entwurf. */
export const nachweisAdresse = (person: string, jahr: number, art: 'Excel' | 'Pdf', fassung?: number) =>
  `/api${jahrPfad(person, jahr)}/${art}${fassung === undefined ? '' : `?fassung=${fassung}`}`

export const sicherungAbfrage = queryOptions({ queryKey: ['sicherung'], queryFn: ({ signal }) => hole<Sicherung>('/sicherung', signal) })

// Nach jeder Änderung ist alles neu zu rechnen: Eine andere Zuordnung wirkt auf alles, was danach kam.
const danachNeu = () => queryClient.invalidateQueries()

export const speichereZuordnung = (id: string, eingabe: Zuordnungseingabe) => sende('PUT', zuordnungPfad(id), eingabe).then(danachNeu)
export const loescheZuordnung = (id: string) => sende('DELETE', zuordnungPfad(id)).then(danachNeu)
export const schreibeFest = (person: string, jahr: number) => sende('PUT', `${jahrPfad(person, jahr)}/abschluss`).then(danachNeu)
export const oeffneJahr = (person: string, jahr: number, grund: string) => sende('POST', `${jahrPfad(person, jahr)}/oeffnen`, { grund }).then(danachNeu)
export const merkePlan = (auftrag: Planauftrag, notiz: string) => sende('POST', '/planung/vormerkungen', { auftrag, notiz }).then(danachNeu)
export const verwerfePlan = (id: string) => sende('DELETE', `/planung/vormerkungen/${id}`).then(danachNeu)
export const nimmSchluessel = (pem: string) => sende('PUT', '/sicherung/schluessel', { pem }).then(danachNeu)
export const sperreZugang = () => sende('DELETE', '/sicherung/zugang').then(danachNeu)

/** Die Dateien für die NAS. Der Zugangsschlüssel darin kommt nur dieses eine Mal. */
export const legeZugangAn = async (adresse: string) => {
  const dateien = await (await sende('POST', '/sicherung/zugang', { adresse })).blob()
  void danachNeu()
  return dateien
}
