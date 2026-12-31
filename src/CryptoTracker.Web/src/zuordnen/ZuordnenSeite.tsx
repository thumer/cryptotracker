import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query'
import { getRouteApi, Link, useNavigate } from '@tanstack/react-router'
import { ArrowLeft, ArrowRight, ChevronRight } from 'lucide-react'
import { useMemo, useState } from 'react'
import { loescheZuordnung, speichereZuordnung, wirkungAbfrage, zuordnungAbfrage } from '../api/abfragen.ts'
import type { Wirkung, Zuordnung } from '../api/typen.ts'
import { eingabefeld, Fehler, Hinweis, Karte, Knopf, Laedt, TopfMarke } from '../ui/Bausteine.tsx'
import { cx } from '../ui/cx.ts'
import { anzahl, datum, datumUhrzeit, euro, menge } from '../ui/format.ts'
import { useVerzoegert } from '../ui/verzoegert.ts'
import { artMitZweck } from '../vorgaenge/texte.ts'
import { ausPosten, dieselbe, offen, teile } from './auswahl.ts'
import { PostenAuswahl } from './PostenAuswahl.tsx'

const route = getRouteApi('/vorgaenge/$id/zuordnen')

/** Legt fest, welche Coins bei einem vergangenen Vorgang gegangen sind. */
export function ZuordnenSeite() {
  const { id } = route.useParams()
  const abfrage = useQuery(zuordnungAbfrage(id))
  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  // Nach dem Speichern beginnt die Seite mit dem neuen Stand.
  return <Formular key={abfrage.data.verlauf.length} daten={abfrage.data} />
}

function Formular({ daten }: { daten: Zuordnung }) {
  const { vorgang, posten, symbol, gesucht, eintrag, vorschlag } = daten
  const id = vorgang.id
  const navigate = useNavigate()
  const bisher = useMemo(() => ausPosten(posten, 'gewaehlt'), [posten])
  const [auswahl, setAuswahl] = useState(bisher)
  const [gesperrt, setGesperrt] = useState(!(eintrag?.altbestandFreigegeben ?? false))
  const [begruendung, setBegruendung] = useState(eintrag?.begruendung ?? '')

  const altGewaehlt = posten.some((p) => p.topf === 'Altbestand' && (auswahl[p.id] ?? 0) > 0)
  const fehltFreigabe = daten.freigabe && gesperrt && altGewaehlt
  const gueltig = offen(auswahl, gesucht) === 0 && posten.every((p) => (auswahl[p.id] ?? 0) <= p.menge * (1 + 1e-12))
  const geaendert = !dieselbe(auswahl, bisher)

  const eingabe = useVerzoegert(useMemo(() => ({ teile: teile(auswahl), altbestandFreigegeben: !gesperrt }), [auswahl, gesperrt]))
  const wirkung = useQuery({ ...wirkungAbfrage(id, eingabe), enabled: gueltig, placeholderData: keepPreviousData })

  const festgeschrieben = daten.festgeschrieben ?? (geaendert && gueltig && !wirkung.isPlaceholderData ? wirkung.data?.festgeschrieben : null) ?? null

  const zurueck = () => navigate({ to: '/vorgaenge/$id', params: { id } })
  const speichern = useMutation({
    mutationFn: () => speichereZuordnung(id, { teile: teile(auswahl), altbestandFreigegeben: daten.freigabe && !gesperrt, begruendung }), onSuccess: zurueck,
  })
  const standard = useMutation({ mutationFn: () => loescheZuordnung(id), onSuccess: zurueck })
  const fehler = speichern.error ?? standard.error

  return (
    <div className="grid grid-cols-1 gap-6">
      <div>
        <Link to="/vorgaenge/$id" params={{ id }} className="-ml-2 inline-flex min-h-11 items-center gap-1.5 rounded-control px-2 text-ink-muted no-underline hover:text-ink">
          <ArrowLeft aria-hidden="true" className="size-4" />
          Zurück zum Vorgang
        </Link>
        <h1 className="mt-1">Welche Coins gingen weg?</h1>
        <p className="mt-1.5 text-ink-muted">
          {artMitZweck(vorgang.art)} am {datum(vorgang.tag)}: <span className="font-medium text-ink tabular-nums">{menge(gesucht)} {symbol}</span>, {vorgang.person}: {vorgang.walletname}
          {vorgang.nachWalletname ? ` → ${vorgang.nachWalletname}` : null}
        </p>
      </div>

      {vorschlag && !dieselbe(auswahl, Object.fromEntries(vorschlag.teile.map((t) => [t.postenId, t.menge]))) ? (
        <Hinweis art="warnung">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <p>Am {datum(vorschlag.tag)} hast du dafür einen Verkauf geplant.</p>
            <Knopf groesse="klein" onClick={() => setAuswahl(Object.fromEntries(vorschlag.teile.map((t) => [t.postenId, t.menge])))}>Geplante Coins übernehmen</Knopf>
          </div>
        </Hinweis>
      ) : null}
      {daten.festgeschrieben ? <Hinweis art="warnung">{daten.festgeschrieben}</Hinweis> : null}
      {daten.nurHerkunft ? (
        <Hinweis>
          Seit 2023 gilt im Neubestand je Wallet ein Durchschnittspreis. Andere Coins aus dem Neubestand ändern deshalb nur die Herkunft, nicht die Steuer. Ob Alt oder Neu geht, macht einen Unterschied.
        </Hinweis>
      ) : null}

      <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-[minmax(0,1fr)_21rem]">
        <PostenAuswahl symbol={symbol} gesucht={gesucht} alle={posten} auswahl={auswahl} onAuswahl={setAuswahl} gesperrt={daten.freigabe ? gesperrt : null} onSperre={setGesperrt} />

        <div className="grid grid-cols-1 gap-4 lg:sticky lg:top-20">
          <Karte className="p-4 sm:p-5">
            <h2 className="text-lg">Das ändert sich</h2>
            {!gueltig ? (
              <p className="mt-2 text-ink-muted">Sobald die ganze Menge verteilt ist, steht hier die Wirkung.</p>
            ) : wirkung.isError ? (
              <div className="mt-2"><Fehler fehler={wirkung.error} /></div>
            ) : wirkung.data ? (
              <Wirkungsliste wirkung={wirkung.data} geaendert={geaendert} blass={wirkung.isPlaceholderData} />
            ) : (
              <p className="mt-2 text-ink-muted">Wird gerechnet …</p>
            )}
          </Karte>

          <label className="grid gap-1.5 font-medium">
            Begründung (freiwillig)
            <textarea rows={2} value={begruendung} onChange={(e) => setBegruendung(e.target.value)} className={cx(eingabefeld, 'py-2 font-normal')} />
            <span className="text-sm font-normal text-ink-muted">Steht mit Datum im Verlauf, falls das Finanzamt nachfragt.</span>
          </label>
          {fehltFreigabe ? <Hinweis art="warnung">In dieser Auswahl steckt Altbestand. Zum Speichern bitte zuerst freigeben.</Hinweis> : null}
          {festgeschrieben && !daten.festgeschrieben ? <Hinweis art="warnung">{festgeschrieben}</Hinweis> : null}
          {fehler ? <Fehler fehler={fehler} /> : null}
          <div className="flex flex-wrap gap-2">
            <Knopf art="haupt" disabled={!gueltig || fehltFreigabe || festgeschrieben !== null || speichern.isPending} onClick={() => speichern.mutate()}>
              {geaendert ? 'Speichern' : 'So bestätigen'}
            </Knopf>
            {eintrag ? <Knopf disabled={daten.festgeschrieben !== null || standard.isPending} onClick={() => standard.mutate()}>Festlegung aufheben</Knopf> : null}
          </div>
        </div>
      </div>

      {daten.verlauf.length > 0 ? <Verlauf daten={daten} /> : null}
    </div>
  )
}

function Wirkungsliste({ wirkung, geaendert, blass }: { wirkung: Wirkung; geaendert: boolean; blass: boolean }) {
  const { jahre, bestand, passtNichtMehr } = wirkung
  if (!geaendert) return <p className="mt-2 text-ink-muted">Noch nichts. Das ist die Auswahl, die jetzt gilt.</p>
  return (
    <div aria-live="polite" className={cx('mt-2 grid gap-4 transition-opacity', blass && 'opacity-60')}>
      {jahre.length + bestand.length === 0 ? <p>Steuer und Bestand bleiben gleich. Nur die Herkunft ist eine andere.</p> : null}
      {jahre.map((j) => (
        <div key={`${j.person}-${j.jahr}`}>
          <h3>Steuer {j.jahr}, {j.person}</h3>
          {j.steuerVorher === j.steuerNachher ? <p className="tabular-nums">bleibt {euro(j.steuerNachher)}</p> : <Vergleich vorher={euro(j.steuerVorher)} nachher={euro(j.steuerNachher)} />}
          <p className="text-sm text-ink-muted tabular-nums">
            Gewinn {j.gewinnVorher === null ? 'offen' : euro(j.gewinnVorher)} → {j.gewinnNachher === null ? 'offen' : euro(j.gewinnNachher)}
          </p>
        </div>
      ))}
      {bestand.length > 0 ? (
        <div>
          <h3>Bestand heute</h3>
          <ul className="grid gap-2">
            {bestand.map((b) => (
              <li key={`${b.person}-${b.symbol}-${b.topf}`} className="grid gap-0.5">
                <span className="flex flex-wrap items-center gap-2 text-sm text-ink-muted">{b.person}, {b.symbol} <TopfMarke topf={b.topf} /></span>
                <Vergleich vorher={menge(b.vorher)} nachher={menge(b.nachher)} />
              </li>
            ))}
          </ul>
        </div>
      ) : null}
      {passtNichtMehr.length > 0 ? (
        <Hinweis art="warnung">
          <p>{anzahl(passtNichtMehr.length, 'spätere Festlegung passt', 'spätere Festlegungen passen')} dann nicht mehr und {passtNichtMehr.length === 1 ? 'steht' : 'stehen'} unter „Zu klären“:</p>
          <ul className="mt-1 list-inside list-disc">
            {passtNichtMehr.map((z) => <li key={z.id}>{artMitZweck(z.art)} am {datum(z.tag)}</li>)}
          </ul>
        </Hinweis>
      ) : null}
    </div>
  )
}

const Vergleich = ({ vorher, nachher }: { vorher: string; nachher: string }) => (
  <p className="flex flex-wrap items-center gap-x-2 tabular-nums">
    <span className="text-ink-muted">{vorher}</span>
    <ArrowRight aria-label="wird zu" className="size-4 text-ink-faint" />
    <span className="font-semibold">{nachher}</span>
  </p>
)

function Verlauf({ daten }: { daten: Zuordnung }) {
  return (
    <details className="group">
      <summary className="flex min-h-11 w-fit items-center gap-1.5 rounded-control font-medium text-ink-muted hover:text-ink">
        <ChevronRight aria-hidden="true" className="size-4 transition-transform group-open:rotate-90" />
        Verlauf: {anzahl(daten.verlauf.length, 'Entscheidung', 'Entscheidungen')}
      </summary>
      <ul className="mt-2 grid gap-2">
        {daten.verlauf.map((e, i) => (
          <li key={i} className="rounded-card border border-line bg-surface px-4 py-3">
            <p className="font-medium">{datumUhrzeit(e.zeit)}: {e.teile === null ? 'Festlegung aufgehoben, es gilt die automatische Auswahl' : 'Coins festgelegt'}</p>
            {e.teile !== null ? (
              <p className="text-sm text-ink-muted tabular-nums">
                {e.teile.map((t) => {
                  const p = daten.posten.find((x) => x.id === t.postenId)
                  return `${menge(t.menge)} ${daten.symbol} ${p ? `vom ${datum(p.herkunft.tag)}` : 'aus einem früheren Stand'}`
                }).join(', ')}
                {e.altbestandFreigegeben ? '. Altbestand war freigegeben.' : null}
              </p>
            ) : null}
            {e.begruendung ? <p className="text-[0.9375rem]">„{e.begruendung}“</p> : null}
          </li>
        ))}
      </ul>
    </details>
  )
}
