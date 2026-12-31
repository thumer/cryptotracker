import { useQuery } from '@tanstack/react-query'
import { Link, Outlet } from '@tanstack/react-router'
import { Calculator, CircleHelp, Download, Landmark, List, MessagesSquare, UserRound, Wallet } from 'lucide-react'
import { klaerungAbfrage, sicherungAbfrage, standAbfrage } from '../api/abfragen.ts'
import { useSession } from '../konto/auth/session.tsx'
import { datum, datumUhrzeit } from '../ui/format.ts'

const eintrag =
  'relative flex min-h-11 items-center justify-center gap-2 rounded-control px-3 font-medium whitespace-nowrap max-sm:min-w-0 max-sm:flex-1 max-sm:flex-col max-sm:gap-0.5 max-sm:px-0.5 max-sm:py-1.5 max-sm:text-xs text-ink-muted no-underline hover:bg-sunken hover:text-ink data-[status=active]:bg-accent-soft data-[status=active]:text-accent'

const fusslink = 'inline-flex min-h-11 items-center'

export function Rahmen() {
  const { session, signOut } = useSession()
  const person = session.status === 'signedIn' ? session : null
  const verwaltet = person?.user.isAdmin === true
  const stand = useQuery(standAbfrage).data
  const klaerung = useQuery(klaerungAbfrage).data
  const sicherung = useQuery({ ...sicherungAbfrage, enabled: verwaltet }).data
  const letzte = sicherung?.laeufe.find((l) => l.lesbar)
  const offen = klaerung ? klaerung.offen.length + klaerung.offeneWege.length + klaerung.notizen.length : 0

  return (
    <div className="flex min-h-dvh flex-col">
      <header className="sticky top-0 z-20 border-b border-line bg-surface">
        <div className="mx-auto flex w-full max-w-7xl flex-wrap items-center gap-x-6 px-4 sm:px-6">
          <Link to="/" className="py-3 text-[0.8125rem] font-semibold tracking-[0.08em] text-accent uppercase no-underline max-sm:hidden">
            Cryptotracker
          </Link>
          <nav aria-label="Bereiche" className="flex flex-1 gap-1 py-2 max-sm:justify-between">
            <Link to="/" className={eintrag} activeOptions={{ exact: true, includeSearch: false }}>
              <Wallet aria-hidden="true" className="size-4 max-sm:size-5" />
              Bestand
            </Link>
            <Link to="/vorgaenge" className={eintrag} activeOptions={{ includeSearch: false }}>
              <List aria-hidden="true" className="size-4 max-sm:size-5" />
              Vorgänge
            </Link>
            <Link to="/planen" className={eintrag} activeOptions={{ includeSearch: false }}>
              <Calculator aria-hidden="true" className="size-4 max-sm:size-5" />
              <span><span className="max-sm:hidden">Verkauf </span><span className="max-sm:capitalize">planen</span></span>
            </Link>
            <Link to="/finanzamt" className={eintrag} activeOptions={{ includeSearch: false }}>
              <Landmark aria-hidden="true" className="size-4 max-sm:size-5" />
              Finanzamt
            </Link>
            <Link to="/zu-klaeren" className={eintrag}>
              <CircleHelp aria-hidden="true" className="size-4 max-sm:size-5" />
              Zu klären
              {offen > 0 ? <span className="rounded-full bg-warning-soft px-1.5 text-sm text-warning tabular-nums max-sm:absolute max-sm:top-0.5 max-sm:left-[calc(50%+0.375rem)] max-sm:text-xs">{offen}</span> : null}
            </Link>
          </nav>
          {/* Am Handy steht der Knopf auf den Seiten Bestand und Vorgänge. */}
          <div className="flex gap-1 max-sm:hidden">
          <Link to="/assistent" className={eintrag} activeOptions={{ includeSearch: false }}>
            <MessagesSquare aria-hidden="true" className="size-4" />
            <span className="max-xl:sr-only">Assistent</span>
          </Link>
          <Link to="/importieren" className={eintrag} activeOptions={{ includeSearch: false }}>
            <Download aria-hidden="true" className="size-4" />
            <span className="max-xl:sr-only">Einlesen</span>
          </Link>
          {person && !person.demoMode ? (
            <Link to="/mein-zugang" className={eintrag} title={person.user.displayName}>
              <UserRound aria-hidden="true" className="size-4" />
              <span className="sr-only">Mein Zugang</span>
            </Link>
          ) : null}
          </div>
        </div>
      </header>

      {stand?.beispiel ? (
        <p className="bg-warning-soft px-4 py-2 text-center text-sm text-warning">Das sind erfundene Beispieldaten.</p>
      ) : null}

      {sicherung?.lage === 'Ueberfaellig' ? (
        <p className="bg-warning-soft px-4 py-2 text-center text-sm text-warning">
          {letzte ? `Seit ${datumUhrzeit(letzte.zeit)} wurde nichts mehr gesichert.` : 'Es ist noch keine Sicherung angekommen.'} <Link to="/sicherung" className="font-medium text-warning underline">Nachsehen</Link>
        </p>
      ) : null}

      <main className="mx-auto w-full max-w-7xl flex-1 px-4 pt-6 pb-12 sm:px-6 lg:pt-8">
        <Outlet />
      </main>

      <footer className="mx-auto w-full max-w-7xl px-4 pb-6 text-sm text-ink-muted sm:px-6">
        <p>
          {stand?.datenBis ? `Letzter erfasster Vorgang: ${datum(stand.datenBis)}. ` : null}
          {letzte ? `Verschlüsselt gesichert am ${datumUhrzeit(letzte.zeit)}.` : null}
        </p>
        <nav aria-label="Zugang und Sicherung" className="flex flex-wrap gap-x-5">
          {verwaltet ? <Link to="/sicherung" className={fusslink}>{sicherung?.lage === 'NichtEingerichtet' ? 'Sicherung einrichten' : 'Sicherung'}</Link> : null}
          {person && !person.demoMode ? (
            <>
              {verwaltet ? <Link to="/zugaenge" className={fusslink}>Zugänge</Link> : null}
              <Link to="/mein-zugang" className={fusslink}>Mein Zugang</Link>
              <button type="button" onClick={() => void signOut()} className={`${fusslink} text-accent underline underline-offset-[3px] hover:text-accent-hover`}>Abmelden</button>
            </>
          ) : null}
        </nav>
      </footer>
    </div>
  )
}
