import { useMutation, useQuery } from '@tanstack/react-query'
import { getRouteApi, Link } from '@tanstack/react-router'
import { MessageSquarePlus, SendHorizontal, Trash2 } from 'lucide-react'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { assistentAbfrage, frageAssistent, gespraechAbfrage, loescheGespraech, pruefeAssistent } from '../api/abfragen.ts'
import type { Assistentlage, Nachricht } from '../api/typen.ts'
import { Fehler, Hinweis, Karte, Knopf, knopfAussehen, Laedt } from '../ui/Bausteine.tsx'
import { cx } from '../ui/cx.ts'
import { datumUhrzeit, euro } from '../ui/format.ts'
import { beispielfragen, teile } from './text.ts'

const route = getRouteApi('/assistent')

export function AssistentSeite() {
  const abfrage = useQuery(assistentAbfrage)
  const { gespraech } = route.useSearch()
  const navigate = route.useNavigate()
  const oeffne = (id: string | undefined) => void navigate({ search: { gespraech: id } })
  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  const lage = abfrage.data
  return (
    <div className="grid grid-cols-1 gap-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1>Assistent</h1>
        {gespraech ? <Link to="/assistent" className={knopfAussehen()}><MessageSquarePlus aria-hidden="true" className="size-4" />Neues Gespräch</Link> : null}
      </div>
      {lage.eingerichtet ? null : <Hinweis art="warnung">Der Assistent ist hier nicht eingerichtet.</Hinweis>}
      <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-[minmax(0,1fr)_18rem]">
        {/* Der Schlüssel bleibt bei einem neuen Gespräch gleich, bis eine Antwort da ist. */}
        <Verlauf key={gespraech ?? 'neu'} id={gespraech} lage={lage} onGespraech={oeffne} />
        <Nebenspalte lage={lage} offen={gespraech} onWeg={() => oeffne(undefined)} />
      </div>
    </div>
  )
}

function Verlauf({ id, lage, onGespraech }: { id: string | undefined; lage: Assistentlage; onGespraech: (id: string) => void }) {
  const abfrage = useQuery({ ...gespraechAbfrage(id ?? ''), enabled: id !== undefined })
  const [text, setText] = useState('')
  const fragen = useMutation({ mutationFn: (frage: string) => frageAssistent(id, frage), onSuccess: (g) => { setText(''); onGespraech(g.id) } })
  const ende = useRef<HTMLDivElement>(null)
  const nachrichten = abfrage.data?.nachrichten ?? []
  const stelle = (frage: string) => { if (frage.trim() !== '' && !fragen.isPending) fragen.mutate(frage.trim()) }

  useEffect(() => { ende.current?.scrollIntoView({ block: 'nearest' }) }, [nachrichten.length, fragen.isPending])

  if (id !== undefined && abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  return (
    <section aria-label="Gespräch" className="grid min-w-0 grid-cols-1 gap-5">
      {id === undefined && !fragen.isPending ? (
        <div className="grid gap-3">
          <p className="max-w-prose text-ink-muted">Frag nach deinen Coins, nach Fehlern in den Daten oder was steuerlich möglich ist. Der Assistent sieht nur nach und ändert nichts.</p>
          <ul className="flex flex-wrap gap-2">
            {beispielfragen.map((f) => <li key={f}><Knopf groesse="klein" className="!whitespace-normal text-left" disabled={!lage.eingerichtet} onClick={() => stelle(f)}>{f}</Knopf></li>)}
          </ul>
        </div>
      ) : null}
      {nachrichten.length > 0 || fragen.isPending ? (
        <ol className="grid grid-cols-1 gap-4">
          {nachrichten.map((n, i) => <Eintrag key={i} nachricht={n} />)}
          {fragen.isPending ? <li className="max-w-[min(42rem,100%)] justify-self-end rounded-card bg-accent-soft px-4 py-3 break-words whitespace-pre-wrap">{fragen.variables}</li> : null}
        </ol>
      ) : null}
      <div aria-live="polite">
        {fragen.isPending ? (
          <p className="flex items-center gap-2 text-ink-muted"><span aria-hidden="true" className="size-2 animate-pulse rounded-full bg-accent" />Sieht nach und denkt. Das kann eine Minute dauern …</p>
        ) : null}
      </div>
      {fragen.isError ? <Fehler fehler={fragen.error} /> : null}
      <form className="grid gap-2" onSubmit={(e: FormEvent) => { e.preventDefault(); stelle(text) }}>
        <label className="grid gap-1 text-sm text-ink-muted">
          Deine Frage
          <textarea value={text} rows={3} maxLength={4000} disabled={!lage.eingerichtet} onChange={(e) => setText(e.target.value)}
            onKeyDown={(e) => { if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) { e.preventDefault(); stelle(text) } }}
            className="w-full min-w-0 rounded-control border border-line-strong bg-surface px-3 py-2.5 text-base text-ink" />
        </label>
        <div className="flex flex-wrap items-center gap-3">
          <Knopf type="submit" art="haupt" disabled={!lage.eingerichtet || text.trim() === '' || fragen.isPending}><SendHorizontal aria-hidden="true" className="size-4" />Fragen</Knopf>
          <span className="text-sm text-ink-muted max-sm:hidden">oder Strg + Enter</span>
        </div>
      </form>
      <div ref={ende} />
      <p className="max-w-prose text-sm text-ink-muted">Der Assistent kann sich irren und ersetzt keine Steuerberatung. Zahlen fürs Finanzamt nimm von der Seite „Finanzamt“.</p>
    </section>
  )
}

function Eintrag({ nachricht: n }: { nachricht: Nachricht }) {
  return (
    <li className={cx('grid max-w-[min(42rem,100%)] gap-1', n.vonPerson ? 'justify-self-end' : 'justify-self-start')}>
      <p className="sr-only">{n.vonPerson ? 'Du' : 'Assistent'}</p>
      <div className={cx('rounded-card px-4 py-3 break-words whitespace-pre-wrap', n.vonPerson ? 'bg-accent-soft' : 'border border-line bg-surface')}>
        {n.vonPerson ? n.text : teile(n.text).map((t, i) => t.vorgang
          ? <Link key={i} to="/vorgaenge/$id" params={{ id: t.vorgang }} className="mx-0.5 rounded-control border border-line bg-sunken px-1.5 py-0.5 text-sm whitespace-nowrap no-underline hover:border-accent">Vorgang {t.text}</Link>
          : t.text)}
      </div>
      {n.schritte.length > 0 ? <p className="text-sm text-ink-muted">Nachgesehen: {n.schritte.join(', ')}</p> : null}
    </li>
  )
}

function Nebenspalte({ lage, offen, onWeg }: { lage: Assistentlage; offen: string | undefined; onWeg: () => void }) {
  const loeschen = useMutation({ mutationFn: loescheGespraech })
  const pruefen = useMutation({ mutationFn: pruefeAssistent })
  const [frage, setFrage] = useState<string | null>(null)
  return (
    <aside className="grid min-w-0 grid-cols-1 gap-5">
      {lage.gespraeche.length > 0 ? (
        <Karte>
          <h2 className="border-b border-line px-4 py-3 text-base">Deine Gespräche</h2>
          <ul>
            {lage.gespraeche.map((g) => (
              <li key={g.id} className={cx('border-b border-line last:border-b-0', g.id === offen && 'bg-accent-soft')}>
                <div className="flex items-center gap-1 pr-1">
                  <Link to="/assistent" search={{ gespraech: g.id }} className="min-w-0 flex-1 px-4 py-2.5 text-ink no-underline hover:underline">
                    <span className="block truncate">{g.titel}</span>
                    <span className="block text-sm text-ink-muted">{datumUhrzeit(g.zeit)}</span>
                  </Link>
                  <Knopf art="leise" groesse="klein" aria-label={`${g.titel} löschen`} onClick={() => setFrage(g.id)}><Trash2 aria-hidden="true" className="size-4" /></Knopf>
                </div>
                {frage === g.id ? (
                  <div className="flex flex-wrap items-center gap-2 px-4 pb-3 text-sm">
                    Endgültig löschen?
                    <Knopf groesse="klein" disabled={loeschen.isPending} onClick={() => loeschen.mutate(g.id, { onSuccess: () => { setFrage(null); if (g.id === offen) onWeg() } })}>Löschen</Knopf>
                    <Knopf groesse="klein" art="leise" onClick={() => setFrage(null)}>Behalten</Knopf>
                  </div>
                ) : null}
              </li>
            ))}
          </ul>
          {loeschen.isError ? <Fehler fehler={loeschen.error} /> : null}
        </Karte>
      ) : null}
      <div className="grid gap-2 text-sm text-ink-muted">
        <p>Diesen Monat ungefähr {euro(lage.kosten)} von höchstens {euro(lage.limit)}.</p>
        <details>
          <summary className="flex min-h-9 w-fit items-center rounded-control font-medium hover:text-ink">Was geht an das Sprachmodell?</summary>
          <div className="mt-1 grid gap-2">
            <p>Deine Frage und was dafür nachgesehen wird: Vornamen, Namen der Wallets, Coins, Mengen, Beträge und Daten. Das Modell ({lage.modell}) läuft in Azure und wird in der EU verarbeitet.</p>
            <p>Nie dabei sind Adressen, Transaktionsnummern, Notizen, E-Mail-Adressen und Schlüssel.</p>
            <p>Gespräche siehst nur du. Sie stehen nicht in der Sicherung.</p>
          </div>
        </details>
        {lage.eingerichtet ? <Knopf groesse="klein" className="justify-self-start" disabled={pruefen.isPending} onClick={() => pruefen.mutate()}>{pruefen.isPending ? 'Wird geprüft …' : 'Verbindung prüfen'}</Knopf> : null}
        {pruefen.data ? <p role="status">{pruefen.data.text}</p> : null}
        {pruefen.isError ? <Fehler fehler={pruefen.error} /> : null}
      </div>
    </aside>
  )
}
