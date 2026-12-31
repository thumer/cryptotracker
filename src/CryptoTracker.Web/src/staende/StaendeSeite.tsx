import { useMutation, useQuery } from '@tanstack/react-query'
import { getRouteApi, Link } from '@tanstack/react-router'
import { ArrowLeft, ChevronRight, CircleAlert, CircleCheck, CircleDashed } from 'lucide-react'
import { useState } from 'react'
import { entferneStand, setzeStandnotiz, staendeAbfrage } from '../api/abfragen.ts'
import type { Coinvergleich, Standansicht, Walletstaende } from '../api/typen.ts'
import { CoinName, eingabefeld, Fehler, Hinweis, Karte, Knopf, knopfAussehen, Laedt } from '../ui/Bausteine.tsx'
import { cx } from '../ui/cx.ts'
import { anzahl, datum, datumUhrzeit, menge } from '../ui/format.ts'
import { ergebnistext, geteilt, standtext } from './eingabe.ts'
import { Eintragen } from './Eintragen.tsx'

const route = getRouteApi('/staende')
const zurueck = 'mb-2 inline-flex min-h-11 items-center gap-1.5 text-ink-muted no-underline hover:text-ink'

export function StaendeSeite() {
  const abfrage = useQuery(staendeAbfrage)
  const { wallet } = route.useSearch()
  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  const gewaehlt = abfrage.data.wallets.find((w) => w.wallet === wallet)
  return gewaehlt ? <Einzeln key={gewaehlt.wallet} wallet={gewaehlt} mitBildern={abfrage.data.bilder} /> : <Uebersicht wallets={abfrage.data.wallets} />
}

/** Zeichen, Farbe und Wort zusammen, damit die Farbe nie allein steht. */
export function Standmarke({ stand, className }: { stand: Standansicht | undefined; className?: string }) {
  const [Bild, farbe] = !stand ? [CircleDashed, 'text-ink-muted'] : stand.abweichungen > 0 ? [CircleAlert, 'text-warning'] : [CircleCheck, 'text-accent']
  return <span className={cx('inline-flex items-center gap-1.5 text-sm font-medium', farbe, className)}><Bild aria-hidden="true" className="size-4 shrink-0" />{standtext(stand)}</span>
}

function Uebersicht({ wallets }: { wallets: Walletstaende[] }) {
  return (
    <div className="grid max-w-4xl grid-cols-1 gap-6">
      <div>
        <Link to="/" search={{ nach: 'wallet' }} className={zurueck}><ArrowLeft aria-hidden="true" className="size-4" />Bestand</Link>
        <h1>Geprüfter Stand</h1>
        <p className="mt-1.5 text-ink-muted">Wann du zuletzt nachgesehen hast, was wirklich da ist, und ob es zu den eingelesenen Vorgängen passt.</p>
      </div>
      {[...new Set(wallets.map((w) => w.person))].map((p) => (
        <section key={p} className="grid grid-cols-1 gap-3">
          <h2>{p}</h2>
          <Karte className="overflow-hidden">
            <ul>
              {wallets.filter((w) => w.person === p).map((w) => (
                <li key={w.wallet} className="border-b border-line last:border-b-0">
                  <Link to="/staende" search={{ wallet: w.wallet }} className="flex items-center gap-3 px-4 py-3 text-ink no-underline hover:bg-sunken hover:text-ink sm:px-5">
                    <span className="flex flex-1 flex-wrap items-center justify-between gap-x-4 gap-y-0.5"><span className="font-medium">{w.anzeige}</span><Standmarke stand={w.staende[0]} /></span>
                    <ChevronRight aria-hidden="true" className="size-5 shrink-0 text-ink-faint" />
                  </Link>
                </li>
              ))}
            </ul>
          </Karte>
        </section>
      ))}
    </div>
  )
}

function Einzeln({ wallet: w, mitBildern }: { wallet: Walletstaende; mitBildern: boolean }) {
  const [neu, setNeu] = useState(false)
  const [letzter, ...fruehere] = w.staende
  return (
    <div className="grid max-w-4xl grid-cols-1 gap-6">
      <div>
        <Link to="/staende" className={zurueck}><ArrowLeft aria-hidden="true" className="size-4" />Alle Wallets</Link>
        <h1>{w.anzeige} <span className="font-normal text-ink-muted">{w.person}</span></h1>
        <p className="mt-1.5 text-ink-muted">Verglichen wird immer mit dem Bestand am Tag der Prüfung. Spätere Käufe und Verkäufe ändern das Ergebnis nicht.</p>
      </div>
      {neu ? <Eintragen wallet={w} mitBildern={mitBildern} onFertig={() => setNeu(false)} /> : (
        <>
          <div className="flex flex-wrap gap-3">
            <Knopf art="haupt" onClick={() => setNeu(true)}>Stand eintragen</Knopf>
            {w.boerse ? <Link to="/importieren" search={{ wallet: w.wallet }} className={knopfAussehen()}>Von {w.boerse} holen</Link> : null}
            <Link to="/wallet" search={{ wallet: w.wallet }} className={knopfAussehen()}>Hinein und heraus</Link>
          </div>
          {letzter ? <Stand key={letzter.id} stand={letzter} wallet={w} /> : <Hinweis>Hier wurde noch nie nachgesehen. Sieh in der App der Börse oder am Gerät nach und trag ein, was dort steht.</Hinweis>}
          {fruehere.length > 0 ? (
            <section className="grid grid-cols-1 gap-3">
              <h2>Frühere Prüfungen</h2>
              {fruehere.map((s) => (
                <details key={s.id} className="group">
                  <summary className="flex min-h-11 items-center gap-2 rounded-control hover:bg-sunken"><ChevronRight aria-hidden="true" className="size-4 shrink-0 transition-transform group-open:rotate-90" /><Standmarke stand={s} /></summary>
                  <div className="mt-2"><Stand stand={s} wallet={w} /></div>
                </details>
              ))}
            </section>
          ) : null}
        </>
      )}
    </div>
  )
}

function Stand({ stand: s, wallet: w }: { stand: Standansicht; wallet: Walletstaende }) {
  const { abweichend, passend, offen } = geteilt(s.coins)
  return (
    <Karte className="overflow-hidden">
      <div className="border-b border-line px-4 py-3 sm:px-5">
        <h2 className="flex flex-wrap items-baseline gap-x-3">Stand vom {datum(s.tag)} <Standmarke stand={s} className="sr-only" /></h2>
        <p className="text-[0.9375rem] text-ink-muted">{s.quelle === 'Boerse' ? 'Direkt von der Börse geholt am' : 'Eingetragen am'} {datumUhrzeit(s.zeit)}</p>
      </div>
      {abweichend.length > 0 ? <Vergleich coins={abweichend} /> : (
        <p className="flex items-center gap-2 px-4 py-4 font-medium text-accent sm:px-5"><CircleCheck aria-hidden="true" className="size-5 shrink-0" />Alles, was nachgesehen wurde, {ergebnistext(s)}.</p>
      )}
      {passend.length > 0 ? <Zugeklappt titel={`${anzahl(passend.length, 'Coin stimmt', 'Coins stimmen')}`}><Vergleich coins={passend} /></Zugeklappt> : null}
      {offen.length > 0 ? <Zugeklappt titel={`${anzahl(offen.length, 'Coin', 'Coins')} nicht nachgesehen`}><Vergleich coins={offen} /></Zugeklappt> : null}
      <Fuss stand={s} walletname={w.anzeige} />
    </Karte>
  )
}

const Zugeklappt = ({ titel, children }: { titel: string; children: React.ReactNode }) => (
  <details className="group/z border-t border-line">
    <summary className="flex min-h-11 items-center gap-1.5 px-4 font-medium text-ink-muted hover:text-ink sm:px-5"><ChevronRight aria-hidden="true" className="size-4 transition-transform group-open/z:rotate-90" />{titel}</summary>
    <div className="border-t border-line">{children}</div>
  </details>
)

const Zahl = ({ titel, children, className }: { titel: string; children: React.ReactNode; className?: string }) => (
  <span className={cx('grid grid-cols-[1fr_auto] gap-x-4 sm:block sm:text-right', className)}><span className="block text-sm text-ink-muted">{titel}</span><span className="block tabular-nums">{children}</span></span>
)

const Vergleich = ({ coins }: { coins: Coinvergleich[] }) => (
  <ul>
    {coins.map((c) => (
      <li key={c.symbol} className="grid gap-x-4 gap-y-0.5 border-b border-line px-4 py-3 last:border-b-0 sm:grid-cols-4 sm:items-center sm:px-5">
        <span className="flex items-center gap-1.5 font-medium">{c.stimmt ? <CircleCheck aria-label="stimmt" className="size-4 shrink-0 text-accent" /> : c.echt !== null ? <CircleAlert aria-label="weicht ab" className="size-4 shrink-0 text-warning" /> : null}<CoinName symbol={c.symbol} /></span>
        {c.echt === null ? null : <Zahl titel="Wirklich da">{menge(c.echt)}</Zahl>}
        <Zahl titel="Laut Anwendung">{menge(c.berechnet)}</Zahl>
        {c.echt === null || c.stimmt ? null : <Zahl titel={c.unterschied > 0 ? 'Mehr da' : 'Weniger da'} className="font-semibold text-warning">{menge(Math.abs(c.unterschied))}</Zahl>}
      </li>
    ))}
  </ul>
)

function Fuss({ stand: s, walletname }: { stand: Standansicht; walletname: string }) {
  const [notiz, setNotiz] = useState<string | null>(null)
  const [weg, setWeg] = useState(false)
  const merken = useMutation({ mutationFn: (text: string) => setzeStandnotiz(s.id, text), onSuccess: () => setNotiz(null) })
  const entfernen = useMutation({ mutationFn: () => entferneStand(s.id) })
  const fehler = merken.error ?? entfernen.error
  return (
    <div className="grid gap-3 border-t border-line px-4 py-3 sm:px-5">
      {notiz === null ? (s.notiz ? <p className="whitespace-pre-line"><span className="text-ink-muted">Notiz:</span> {s.notiz}</p> : null) : (
        <form className="grid gap-3" onSubmit={(e) => { e.preventDefault(); merken.mutate(notiz) }}>
          <label className="grid gap-1 text-sm text-ink-muted">Notiz<textarea rows={2} maxLength={500} autoFocus value={notiz} onChange={(e) => setNotiz(e.target.value)} className={cx(eingabefeld, 'py-2')} /></label>
          <div className="flex flex-wrap gap-3"><Knopf type="submit" groesse="klein" disabled={merken.isPending}>Notiz speichern</Knopf><Knopf groesse="klein" art="leise" onClick={() => setNotiz(null)}>Abbrechen</Knopf></div>
        </form>
      )}
      {fehler ? <Fehler fehler={fehler} /> : null}
      <div className="-ml-2 flex flex-wrap items-center gap-x-2">
        {notiz === null ? <Knopf groesse="klein" art="leise" onClick={() => setNotiz(s.notiz ?? '')}>{s.notiz ? 'Notiz ändern' : 'Notiz hinzufügen'}</Knopf> : null}
        {weg ? (
          <>
            <Knopf groesse="klein" disabled={entfernen.isPending} onClick={() => entfernen.mutate()}>Ja, diesen Stand löschen</Knopf>
            <Knopf groesse="klein" art="leise" onClick={() => setWeg(false)}>Behalten</Knopf>
          </>
        ) : <Knopf groesse="klein" art="leise" aria-label={`Stand vom ${datum(s.tag)} bei ${walletname} löschen`} onClick={() => setWeg(true)}>Löschen</Knopf>}
      </div>
    </div>
  )
}
