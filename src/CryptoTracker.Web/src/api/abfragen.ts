import { QueryClient, queryOptions } from '@tanstack/react-query'
import type {
  Abdeckung, Assistentlage, Bestand, Binancelage, Einstufung, Gespraech, Herkunft, Importergebnis, Importuebersicht, Importvorschau, Jahr, Jahreszeile, Klaerung, Plan, Planauftrag, Sicherung, Stand, Topf, Vorgangszeile, Vormerkungsansicht, Wirkung, Zeitraum, Zuordnung, Zuordnungseingabe,
} from './typen.ts'
import { apiErrorFrom } from '../konto/api/client.ts'

/** Eine Ablehnung mit einem Satz vom Server, der sagt, was zu tun ist. */
export class Abgelehnt extends Error {}

async function frage(pfad: string, init: RequestInit): Promise<Response> {
  let antwort: Response
  try {
    antwort = await fetch(`/api${pfad}`, init)
  } catch (fehler) {
    if (fehler instanceof DOMException && fehler.name === 'AbortError') throw fehler
    throw new Error('Die Anwendung ist nicht erreichbar. Bitte die Verbindung prüfen.', { cause: fehler })
  }
  if (antwort.status === 404) throw new Error('Das wurde nicht gefunden. Vielleicht haben sich die Daten geändert.')
  if (antwort.status === 400) throw new Abgelehnt(((await antwort.json()) as { title?: string }).title ?? 'Diese Eingabe passt nicht.')
  if (antwort.status === 401 || antwort.status === 409 || antwort.status === 413 || antwort.status === 429) throw await apiErrorFrom(antwort, pfad)
  if (!antwort.ok) throw new Error('Das hat nicht geklappt. Bitte die Seite neu laden.')
  return antwort
}

const hole = async <T>(pfad: string, signal: AbortSignal) => (await (await frage(pfad, { headers: { Accept: 'application/json' }, signal })).json()) as T

/** Der eigene Kopf zeigt dem Server, dass die Anfrage aus dieser Oberfläche kommt. */
const sende = (methode: 'POST' | 'PUT' | 'DELETE', pfad: string, inhalt?: unknown, signal?: AbortSignal) =>
  frage(pfad, {
    method: methode, headers: { Accept: 'application/json', 'X-Cryptotracker': '1', ...(inhalt instanceof FormData ? {} : { 'Content-Type': 'application/json' }) },
    ...(inhalt === undefined ? {} : { body: inhalt instanceof FormData ? inhalt : JSON.stringify(inhalt) }), ...(signal ? { signal } : {}),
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

export const importAbfrage = queryOptions({ queryKey: ['import'], queryFn: ({ signal }) => hole<Importuebersicht>('/import', signal) })

export const zeitraeumeAbfrage = queryOptions({ queryKey: ['import', 'zeitraeume'], queryFn: ({ signal }) => hole<Abdeckung>('/import/zeitraeume', signal) })

const binancePfad = (wallet: string) => `/import/binance/${encodeURIComponent(wallet)}`

/** Fragt öfter nach, solange ein Abruf läuft. */
export const binanceAbfrage = (wallet: string) =>
  queryOptions({
    queryKey: ['import', 'binance', wallet], queryFn: ({ signal }) => hole<Binancelage>(binancePfad(wallet), signal),
    refetchInterval: (abfrage) => (abfrage.state.data?.lauf?.laeuft ? 700 : false), staleTime: 0,
  })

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
export const legeZugangAn = async () => {
  const dateien = await (await sende('POST', '/sicherung/zugang')).blob()
  void danachNeu()
  return dateien
}

/** Übernimmt ein Paket mit allen Daten; der Server nimmt es nur, solange es noch keine gibt. */
export const spieleEin = (paket: File) => {
  const formular = new FormData()
  formular.set('paket', paket, paket.name)
  return sende('POST', '/sicherung/einspielen', formular).then(danachNeu)
}

export const legeWalletAn = async (name: string, person: string) => {
  const wallet = await (await sende('POST', '/import/wallets', { name, person })).text()
  await danachNeu()
  // Eine einzelne Zeichenkette kommt je nach Anfrage als Text oder als JSON.
  return wallet.replace(/^"|"$/g, '')
}
export const pruefeDateien = async (wallet: string, dateien: readonly File[]) => {
  const formular = new FormData()
  formular.set('wallet', wallet)
  for (const datei of dateien) formular.append('dateien', datei, datei.name)
  return (await (await sende('POST', '/import/vorschau', formular)).json()) as Importvorschau
}
/** `vollstaendig`: Aus diesem Zeitraum enthalten die Dateien alles. */
export const speichereImport = async (id: string, zeilen: readonly number[], vollstaendig: Zeitraum | null) => {
  const ergebnis = (await (await sende('POST', `/import/vorschau/${id}`, { zeilen, vollstaendig })).json()) as Importergebnis
  await danachNeu()
  return ergebnis
}
export const verwirfImport = (id: string) => sende('DELETE', `/import/${id}`).then(danachNeu)
export const merkeZeitraum = (wallet: string, z: Zeitraum) => sende('POST', '/import/zeitraeume', { wallet, ...z }).then(danachNeu)
export const entferneZeitraum = (id: string) => sende('DELETE', `/import/zeitraeume/${id}`).then(danachNeu)
export const setzeListe = (wallet: string, vorhanden: boolean) => sende('PUT', `/import/wallets/${encodeURIComponent(wallet)}/liste`, { vorhanden }).then(danachNeu)
export const holeKurse = async () => {
  const fehlen = (await (await sende('POST', '/import/kurse')).json()) as number
  await danachNeu()
  return fehlen
}
export const ordneEin = (vorgangId: string, einordnung: { einstufung?: Einstufung; gegenwallet?: string }) =>
  sende('PUT', `/import/einordnung/${encodeURIComponent(vorgangId)}`, einordnung).then(danachNeu)

const binanceNeu = (wallet: string) => () => queryClient.invalidateQueries({ queryKey: ['import', 'binance', wallet] })
export const merkeBinance = (wallet: string, schluessel: string, geheimnis: string) => sende('PUT', `${binancePfad(wallet)}/schluessel`, { schluessel, geheimnis }).then(binanceNeu(wallet))
export const entferneBinance = (wallet: string) => sende('DELETE', `${binancePfad(wallet)}/schluessel`).then(binanceNeu(wallet))
export const starteBinance = (wallet: string, ab: string) => sende('POST', `${binancePfad(wallet)}/abruf`, { ab }).then(binanceNeu(wallet))
export const brichBinanceAb = (wallet: string) => sende('DELETE', `${binancePfad(wallet)}/abruf`).then(binanceNeu(wallet))

export const assistentAbfrage = queryOptions({ queryKey: ['assistent'], queryFn: ({ signal }) => hole<Assistentlage>('/assistent', signal) })
export const gespraechAbfrage = (id: string) =>
  queryOptions({ queryKey: ['assistent', id], queryFn: ({ signal }) => hole<Gespraech>(`/assistent/gespraeche/${encodeURIComponent(id)}`, signal) })

// An den Zahlen ändert der Assistent nichts; neu zu laden ist nur, was zu ihm gehört.
const assistentNeu = () => queryClient.invalidateQueries({ queryKey: ['assistent'], exact: true })
export const frageAssistent = async (gespraech: string | undefined, text: string) => {
  const antwort = (await (await sende('POST', '/assistent/fragen', { gespraech, text })).json()) as Gespraech
  queryClient.setQueryData(gespraechAbfrage(antwort.id).queryKey, antwort)
  await assistentNeu()
  return antwort
}
export const loescheGespraech = (id: string) => sende('DELETE', `/assistent/gespraeche/${encodeURIComponent(id)}`).then(assistentNeu)
export const pruefeAssistent = async () => (await (await sende('POST', '/assistent/verbindung')).json()) as { text: string }
