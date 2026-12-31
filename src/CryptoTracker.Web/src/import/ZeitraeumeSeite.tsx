import { useMutation, useQuery } from '@tanstack/react-query'
import { getRouteApi, Link } from '@tanstack/react-router'
import { ArrowLeft, CircleAlert, CircleCheck, CircleDashed, X } from 'lucide-react'
import { useState } from 'react'
import { entferneZeitraum, merkeZeitraum, setzeListe, zeitraeumeAbfrage } from '../api/abfragen.ts'
import type { Abdeckung, Luecke, Walletabdeckung, Zeitraum } from '../api/typen.ts'
import { Fehler, Karte, Knopf, knopfAussehen, Laedt, Umschalter } from '../ui/Bausteine.tsx'
import { anzahl, datum, zeitraum } from '../ui/format.ts'
import { achse, bisHeute, lage, lagewort, monatsende, type Lagewort } from './zeitraeume.ts'
import { gueltig, Zeitraumfelder } from './Zeitraumfelder.tsx'

const route = getRouteApi('/zeitraeume')
const streifen = 'repeating-linear-gradient(135deg, var(--warning) 0 1.5px, transparent 1.5px 6px)'

const zeichen: Record<Lagewort, { Bild: typeof CircleCheck; farbe: string; text: string }> = {
  vollstaendig: { Bild: CircleCheck, farbe: 'text-accent', text: 'Vollständig' },
  luecken: { Bild: CircleAlert, farbe: 'text-warning', text: 'Es fehlt etwas' },
  leer: { Bild: CircleDashed, farbe: 'text-ink-muted', text: 'Noch nichts da' },
  ohneListe: { Bild: CircleDashed, farbe: 'text-ink-muted', text: 'Nichts einzulesen' },
}

export function ZeitraeumeSeite() {
  const abfrage = useQuery(zeitraeumeAbfrage)
  const { person } = route.useSearch()
  const navigate = route.useNavigate()
  return (
    <div className="grid grid-cols-1 gap-6">
      <div>
        <Link to="/importieren" className="mb-2 inline-flex min-h-11 items-center gap-1.5 text-ink-muted no-underline hover:text-ink"><ArrowLeft aria-hidden="true" className="size-4" />Einlesen</Link>
        <h1>Was ist schon eingelesen?</h1>
        <p className="mt-1.5 max-w-3xl text-ink-muted">Grün ist, was laut deiner Angabe vollständig ist. Bei allem anderen weiß die Anwendung nicht, ob noch etwas fehlt.</p>
      </div>
      {abfrage.isPending ? <Laedt /> : abfrage.isError ? <Fehler fehler={abfrage.error} /> : (
        <Uebersicht daten={abfrage.data} person={person} onPerson={(p) => void navigate({ search: { person: p }, replace: true })} />
      )}
    </div>
  )
}

function Uebersicht({ daten, person, onPerson }: { daten: Abdeckung; person: string | undefined; onPerson: (p: string | undefined) => void }) {
  const personen = [...new Set(daten.wallets.map((w) => w.person))]
  const gewaehlt = personen.find((p) => p === person)
  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-x-6 gap-y-3">
        {personen.length > 1 ? (
          <Umschalter titel="Person" wert={gewaehlt ?? ''} wahl={[{ wert: '', text: 'Alle' }, ...personen.map((p) => ({ wert: p, text: p }))]} onWahl={(p) => onPerson(p === '' ? undefined : p)} />
        ) : null}
        <Legende />
      </div>
      {personen.filter((p) => gewaehlt === undefined || p === gewaehlt).map((p) => (
        <section key={p} className="grid grid-cols-1 gap-3">
          <h2>{p}</h2>
          <Karte>
            <ul>{daten.wallets.filter((w) => w.person === p).map((w) => <Zeile key={w.wallet} wallet={w} daten={daten} />)}</ul>
          </Karte>
        </section>
      ))}
    </>
  )
}

const Legende = () => (
  <ul className="flex flex-wrap gap-x-5 gap-y-1 text-sm text-ink-muted">
    <li className="flex items-center gap-2"><span aria-hidden="true" className="h-3 w-6 rounded-sm bg-accent" />Vollständig</li>
    <li className="flex items-center gap-2"><span aria-hidden="true" className="h-3 w-6 rounded-sm bg-warning-soft" style={{ backgroundImage: streifen }} />Unklar oder fehlt</li>
    <li className="flex items-center gap-2"><span aria-hidden="true" className="h-3 w-0.5 bg-ink" />Monat mit Einträgen</li>
  </ul>
)

function Zeile({ wallet: w, daten }: { wallet: Walletabdeckung; daten: Abdeckung }) {
  const [offen, setOffen] = useState<Zeitraum | null>(null)
  const wort = lagewort(w)
  const { Bild, farbe, text } = zeichen[wort]
  const eintraege = w.monate.reduce((s, m) => s + m.eintraege, 0)
  return (
    <li className="grid gap-3 border-b border-line px-4 py-4 last:border-b-0 sm:px-5">
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
        <h3>{w.anzeige} <span className="text-sm font-normal text-ink-muted">{anzahl(eintraege, 'Eintrag', 'Einträge')}</span></h3>
        <p className={`flex items-center gap-1.5 text-sm font-medium ${farbe}`}><Bild aria-hidden="true" className="size-4" />{text}</p>
      </div>
      {w.beginn ? <Balken wallet={w} daten={daten} /> : null}
      {w.luecken.length > 0 ? (
        <ul className="grid gap-2">
          {w.luecken.map((l) => <Lueckenzeile key={l.von} luecke={l} wallet={w} heute={daten.heute} onVollstaendig={() => setOffen({ von: l.von, bis: l.bis })} />)}
        </ul>
      ) : null}
      {offen ? <Angabe key={`${offen.von}${offen.bis}`} wallet={w} start={offen} onFertig={() => setOffen(null)} /> : null}
      <Verwalten wallet={w} onNeu={() => setOffen({ von: w.beginn ?? '', bis: daten.heute })} />
    </li>
  )
}

function Balken({ wallet: w, daten }: { wallet: Walletabdeckung; daten: Abdeckung }) {
  const bogen = achse(daten)
  const stil = (z: Zeitraum) => { const { left, width } = lage(z, bogen); return { left: `${left}%`, width: `${width}%` } }
  const beschreibung = [
    ...w.vollstaendig.map((z) => `vollständig ${zeitraum(z.von, z.bis)}`),
    ...w.luecken.map((l) => `unklar oder fehlt ${zeitraum(l.von, l.bis)}`),
  ].join(', ')
  return (
    <div>
      <div role="img" aria-label={beschreibung || `Einträge ab ${datum(w.beginn ?? daten.heute)}`} className="relative h-6 rounded-sm bg-sunken">
        {w.luecken.map((l) => <span key={l.von} title={`Unklar oder fehlt: ${zeitraum(l.von, l.bis)}`} className="absolute inset-y-0 min-w-0.5 rounded-sm bg-warning-soft" style={{ ...stil(l), backgroundImage: streifen }} />)}
        {w.vollstaendig.map((z) => <span key={z.von} title={`Vollständig: ${zeitraum(z.von, z.bis)}`} className="absolute inset-y-0 min-w-0.5 rounded-sm bg-accent" style={stil(z)} />)}
        {bogen.jahre.slice(1).map((j) => <span key={j} aria-hidden="true" className="absolute inset-y-0 w-px bg-surface" style={{ left: `${lage({ von: `${j}-01-01`, bis: `${j}-01-01` }, bogen).left}%` }} />)}
        {/* Unter dem Balken, damit sie auf jeder Farbe zu sehen sind. */}
        {w.monate.map((m) => (
          <span key={m.monat} title={`${m.monat.slice(5, 7)}/${m.monat.slice(0, 4)}: ${anzahl(m.eintraege, 'Eintrag', 'Einträge')}`}
            className="absolute -bottom-2 h-1.5 min-w-0.5 bg-ink" style={{ ...stil({ von: m.monat, bis: monatsende(m.monat) }), maxWidth: '0.25rem' }} />
        ))}
      </div>
      <div aria-hidden="true" className="relative mt-3 h-4 text-xs text-ink-muted tabular-nums">
        {bogen.jahre.map((j, i) => (
          <span key={j} className={`absolute ${bogen.jahre.length > 6 && i % 2 === 1 ? 'max-sm:hidden' : ''}`} style={{ left: `${lage({ von: `${j}-01-01`, bis: `${j}-01-01` }, bogen).left}%` }}>
            <span className={bogen.jahre.length > 6 ? 'sm:hidden' : 'hidden'}>’{String(j).slice(2)}</span><span className={bogen.jahre.length > 6 ? 'max-sm:hidden' : ''}>{j}</span>
          </span>
        ))}
      </div>
    </div>
  )
}

function Lueckenzeile({ luecke: l, wallet: w, heute, onVollstaendig }: { luecke: Luecke; wallet: Walletabdeckung; heute: string; onVollstaendig: () => void }) {
  return (
    <li className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2 rounded-control bg-sunken px-3 py-2">
      <span>
        <span className="font-medium">{bisHeute(l, heute) ? `Seit ${datum(l.von)}` : zeitraum(l.von, l.bis)}</span>{' '}
        <span className="text-[0.9375rem] text-ink-muted">{l.eintraege === 0 ? 'nichts eingelesen' : `${anzahl(l.eintraege, 'Eintrag', 'Einträge')} da, vollständig?`}</span>
      </span>
      <span className="flex flex-wrap gap-2">
        <Link to="/importieren" search={{ wallet: w.wallet }} className={knopfAussehen('neben', 'klein')}>Einlesen</Link>
        <Knopf groesse="klein" art="leise" onClick={onVollstaendig}>Ist vollständig</Knopf>
      </span>
    </li>
  )
}

/** Nachtragen, was schon früher vollständig eingelesen wurde. */
function Angabe({ wallet: w, start, onFertig }: { wallet: Walletabdeckung; start: Zeitraum; onFertig: () => void }) {
  const [wert, setWert] = useState(start)
  const merken = useMutation({ mutationFn: () => merkeZeitraum(w.wallet, wert), onSuccess: onFertig })
  return (
    <form className="grid gap-3 rounded-card border border-line-strong p-4" onSubmit={(e) => { e.preventDefault(); merken.mutate() }}>
      <p className="font-medium">Aus diesem Zeitraum ist bei {w.anzeige} alles da:</p>
      <Zeitraumfelder wert={wert} onWert={setWert} />
      <p className="text-sm text-ink-muted">Käufe, Verkäufe, Tausche, Ein- und Auszahlungen. Auch wenn es in dieser Zeit nur wenige oder gar keine gab.</p>
      {merken.isError ? <Fehler fehler={merken.error} /> : null}
      <div className="flex flex-wrap gap-3">
        <Knopf type="submit" art="haupt" disabled={!gueltig(wert) || merken.isPending}>Als vollständig merken</Knopf>
        <Knopf art="leise" onClick={onFertig}>Abbrechen</Knopf>
      </div>
    </form>
  )
}

function Verwalten({ wallet: w, onNeu }: { wallet: Walletabdeckung; onNeu: () => void }) {
  const entfernen = useMutation({ mutationFn: entferneZeitraum })
  const liste = useMutation({ mutationFn: (vorhanden: boolean) => setzeListe(w.wallet, vorhanden) })
  const fehler = entfernen.error ?? liste.error
  return (
    <details>
      <summary className="flex min-h-9 w-fit items-center rounded-control text-sm font-medium text-ink-muted hover:text-ink">Angaben ändern</summary>
      <div className="mt-2 grid gap-3">
        {w.angaben.length > 0 ? (
          <ul className="grid gap-1.5">
            {w.angaben.map((a) => (
              <li key={a.id} className="flex flex-wrap items-center gap-x-3">
                <span>Vollständig {zeitraum(a.von, a.bis)}{a.importId ? <span className="text-sm text-ink-muted"> (beim Einlesen angegeben)</span> : null}</span>
                <Knopf groesse="klein" art="leise" disabled={entfernen.isPending} onClick={() => entfernen.mutate(a.id)} aria-label={`Angabe ${zeitraum(a.von, a.bis)} entfernen`}><X aria-hidden="true" className="size-4" />Entfernen</Knopf>
              </li>
            ))}
          </ul>
        ) : null}
        {w.ohneListe ? null : <Knopf groesse="klein" className="justify-self-start" onClick={onNeu}>Zeitraum als vollständig angeben</Knopf>}
        <label className="flex min-h-11 cursor-pointer items-center gap-3">
          <input type="checkbox" className="size-4.5 shrink-0 accent-accent" checked={w.ohneListe} disabled={liste.isPending} onChange={(e) => liste.mutate(!e.target.checked)} />
          Hier gibt es nichts einzulesen, zum Beispiel bei einem Ledger
        </label>
        {fehler ? <Fehler fehler={fehler} /> : null}
      </div>
    </details>
  )
}
