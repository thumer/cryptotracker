import { useMutation, useQuery } from '@tanstack/react-query'
import { getRouteApi, Link } from '@tanstack/react-router'
import { ArrowLeft, ChevronRight, FileSpreadsheet, FileText, Lock, LockOpen } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { jahrAbfrage, klaerungAbfrage, nachweisAdresse, oeffneJahr, schreibeFest, setzeVerjaehrt } from '../api/abfragen.ts'
import type { Bestandszeile, Fassung, Jahr, Veraeusserung } from '../api/typen.ts'
import { CoinName, eingabefeld, Fehler, Hinweis, Karte, Knopf, knopfAussehen, Laedt, TopfMarke, Zahl } from '../ui/Bausteine.tsx'
import { cx } from '../ui/cx.ts'
import { anzahl, datum, datumUhrzeit, euro, menge } from '../ui/format.ts'
import { bedarfText, kennzahlen, saldo } from './texte.ts'

const route = getRouteApi('/finanzamt/$person/$jahr')

export function JahrSeite() {
  const { person, jahr } = route.useParams()
  const abfrage = useQuery(jahrAbfrage(person, Number(jahr)))
  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  return <Ansicht key={`${person}-${jahr}`} daten={abfrage.data} />
}

function Ansicht({ daten }: { daten: Jahr }) {
  const { nachweis: n, abweichung, fassungen } = daten
  const gueltig = fassungen.find((f) => f.gueltig)
  // Festgeschrieben zählt, was damals herauskam, auch wenn sich die Daten danach geändert haben.
  const e = gueltig?.ergebnis ?? n.ergebnis
  const klaerung = useQuery(klaerungAbfrage).data
  const fragen = klaerung ? klaerung.offen.length + klaerung.offeneWege.length + klaerung.notizen.length : 0
  const s = saldo(e)

  return (
    <div className="grid grid-cols-1 gap-6">
      <div>
        <Link to="/finanzamt" search={{ person: n.person }} className="-ml-2 inline-flex min-h-11 items-center gap-1.5 rounded-control px-2 text-ink-muted no-underline hover:text-ink">
          <ArrowLeft aria-hidden="true" className="size-4" />
          Alle Jahre
        </Link>
        <h1 className="mt-1">{n.jahr}, {n.person}</h1>
        <p className="mt-1.5 flex flex-wrap items-center gap-x-1.5 text-ink-muted">
          {gueltig ? <><Lock aria-hidden="true" className="size-4 text-accent" />Festgeschrieben am {datumUhrzeit(gueltig.zeit)}, Fassung {gueltig.fassung}</> : 'Noch nicht festgeschrieben'}
        </p>
      </div>

      {abweichung ? <Hinweis art="warnung">{abweichung}</Hinweis> : null}

      <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-[minmax(0,1fr)_21rem]">
        <div className="grid grid-cols-1 gap-6">
          <Karte className="grid grid-cols-1 gap-4 p-4 sm:p-5">
            <h2>{daten.verjaehrt ? 'Verjährt' : bedarfText[n.einschaetzung.bedarf]}</h2>
            {daten.verjaehrt ? <p>Das hast du am {datum(daten.verjaehrt)} so vermerkt. Ohne den Vermerk würde gelten:</p> : null}
            <div className="grid gap-1.5">{n.einschaetzung.saetze.map((t) => <p key={t}>{t}</p>)}</div>
            <dl className="flex flex-wrap gap-x-10 gap-y-3">
              {n.mitKennzahlen ? (
                <>
                  <Zahl titel={s < 0 ? 'Verlust' : 'Gewinn'} wert={euro(Math.abs(s))} gross zusatz={e.davonZahlungen !== 0 ? `davon Zahlungen mit Coins ${euro(e.davonZahlungen)}` : null} />
                  <Zahl titel="Steuer (27,5 %)" wert={euro(e.offeneSteuer)} gross />
                </>
              ) : null}
              {e.spekulation !== 0 || !n.mitKennzahlen ? <Zahl titel="Innerhalb eines Jahres verkauft" wert={euro(e.spekulation)} gross zusatz="Gewinn oder Verlust, § 31 EStG" /> : null}
              {e.steuerfreierErloes !== 0 ? <Zahl titel="Steuerfrei erlöst" wert={euro(e.steuerfreierErloes)} gross /> : null}
            </dl>
            {n.mitKennzahlen ? <Kennzahlentabelle daten={e} /> : null}
          </Karte>

          {n.offen.length > 0 ? (
            <Hinweis art="warnung">
              <p className="font-medium">Das steht auch im Nachweis als offen:</p>
              <ul className="mt-1 list-inside list-disc">{n.offen.map((t) => <li key={t}>{t}</li>)}</ul>
            </Hinweis>
          ) : null}

          <Veraeusserungen titel="Verkäufe gegen Euro" liste={n.veraeusserungen.filter((v) => v.art === 'Verkauf')} />
          <Veraeusserungen titel="Zahlungen mit Coins" liste={n.veraeusserungen.filter((v) => v.art === 'Zahlung')} />
          <Veraeusserungen titel="Tausche, die als Verkauf gelten" liste={n.veraeusserungen.filter((v) => v.art === 'Tausch')} />
          <Klappe titel="Bestand zu Jahresbeginn und Jahresende"><Bestand jahr={n.jahr} zeilen={n.bestand} /></Klappe>
          <Klappe titel="So wurde gerechnet"><ul className="grid list-disc gap-1.5 pl-5">{n.hinweise.map((t) => <li key={t}>{t}</li>)}</ul></Klappe>
        </div>

        <div className="grid grid-cols-1 gap-4 lg:sticky lg:top-20">
          <Karte className="grid gap-3 p-4 sm:p-5">
            <h2 className="text-lg">Nachweis</h2>
            <p className="text-ink-muted">{gueltig ? 'Genau die Dateien von damals.' : 'Ein Entwurf nach heutigem Stand.'}</p>
            <Dateien person={n.person} jahr={n.jahr} />
          </Karte>
          {gueltig ? <Oeffnen person={n.person} jahr={n.jahr} /> : daten.verjaehrt ? null : <Festschreiben daten={daten} fragen={fragen} />}
          {daten.verjaehrt || daten.verjaehrbar ? <Verjaehrung person={n.person} jahr={n.jahr} verjaehrt={daten.verjaehrt !== null} /> : null}
        </div>
      </div>
      {fassungen.some((f) => !f.gueltig) ? <Fassungen person={n.person} jahr={n.jahr} liste={fassungen.filter((f) => !f.gueltig)} /> : null}
    </div>
  )
}

const Dateien = ({ person, jahr, fassung }: { person: string; jahr: number; fassung?: number }) => (
  <div className="flex flex-wrap gap-2">
    <a href={nachweisAdresse(person, jahr, 'Pdf', fassung)} download className={knopfAussehen()}><FileText aria-hidden="true" className="size-4" />PDF</a>
    <a href={nachweisAdresse(person, jahr, 'Excel', fassung)} download className={knopfAussehen()}><FileSpreadsheet aria-hidden="true" className="size-4" />Excel</a>
  </div>
)

function Festschreiben({ daten: { nachweis: n, sperrgrund }, fragen }: { daten: Jahr; fragen: number }) {
  const [sicher, setSicher] = useState(false)
  const schreiben = useMutation({ mutationFn: () => schreibeFest(n.person, n.jahr) })
  return (
    <Karte className="grid gap-3 p-4 sm:p-5">
      <h2 className="text-lg">Jahr festschreiben</h2>
      <p className="text-ink-muted">Mach das, wenn du die Erklärung abgibst oder den Nachweis aufheben willst. Danach lässt sich keine Zuordnung mehr ändern, die dieses Jahr berührt.</p>
      {sperrgrund ? (
        <Hinweis>{sperrgrund}</Hinweis>
      ) : sicher ? (
        <>
          {n.offen.length > 0 ? <Hinweis art="warnung">{anzahl(n.offen.length, 'Punkt ist', 'Punkte sind')} noch offen und {n.offen.length === 1 ? 'steht' : 'stehen'} dann so im Nachweis.</Hinweis> : null}
          {fragen > 0 ? <Hinweis art="warnung">Unter <Link to="/zu-klaeren">Zu klären</Link> {fragen === 1 ? 'steht noch ein Punkt' : `stehen noch ${fragen} Punkte`}. Bitte schau vorher, ob {fragen === 1 ? 'er dieses Jahr betrifft' : 'sie dieses Jahr betreffen'}.</Hinweis> : null}
          {schreiben.error ? <Fehler fehler={schreiben.error} /> : null}
          <div className="flex flex-wrap gap-2">
            <Knopf art="haupt" disabled={schreiben.isPending} onClick={() => schreiben.mutate()}><Lock aria-hidden="true" className="size-4" />{n.jahr} festschreiben</Knopf>
            <Knopf disabled={schreiben.isPending} onClick={() => setSicher(false)}>Abbrechen</Knopf>
          </div>
        </>
      ) : (
        <Knopf art="haupt" className="w-fit" onClick={() => setSicher(true)}>Festschreiben …</Knopf>
      )}
    </Karte>
  )
}

function Verjaehrung({ person, jahr, verjaehrt }: { person: string; jahr: number; verjaehrt: boolean }) {
  const setzen = useMutation({ mutationFn: () => setzeVerjaehrt(person, jahr, !verjaehrt) })
  return (
    <Karte className="grid gap-3 p-4 sm:p-5">
      <h2 className="text-lg">{verjaehrt ? 'Als verjährt vermerkt' : 'Schon verjährt?'}</h2>
      <p className="text-ink-muted">
        {verjaehrt
          ? 'Das Jahr gilt nicht mehr als offene Aufgabe. Gerechnet wird wie bisher.'
          : 'Üblich sind fünf Jahre nach dem Ende des Jahres, bei hinterzogenen Steuern zehn. Ob es so weit ist, entscheidest du. An den Beträgen ändert sich nichts.'}
      </p>
      {setzen.error ? <Fehler fehler={setzen.error} /> : null}
      <Knopf className="w-fit" disabled={setzen.isPending} onClick={() => setzen.mutate()}>{verjaehrt ? 'Vermerk zurücknehmen' : 'Als verjährt vermerken'}</Knopf>
    </Karte>
  )
}

function Oeffnen({ person, jahr }: { person: string; jahr: number }) {
  const [offen, setOffen] = useState(false)
  const [grund, setGrund] = useState('')
  const oeffnen = useMutation({ mutationFn: () => oeffneJahr(person, jahr, grund) })
  if (!offen)
    return <Knopf className="w-fit" onClick={() => setOffen(true)}><LockOpen aria-hidden="true" className="size-4" />Zum Berichtigen öffnen …</Knopf>
  return (
    <Karte className="grid gap-3 p-4 sm:p-5">
      <h2 className="text-lg">Jahr wieder öffnen</h2>
      <p className="text-ink-muted">Die bisherige Fassung bleibt erhalten. Wurde sie schon erklärt, braucht das Finanzamt eine Berichtigung.</p>
      <label className="grid gap-1.5 font-medium">
        Grund
        <textarea rows={2} value={grund} onChange={(x) => setGrund(x.target.value)} className={cx(eingabefeld, 'py-2 font-normal')} />
      </label>
      {oeffnen.error ? <Fehler fehler={oeffnen.error} /> : null}
      <div className="flex flex-wrap gap-2">
        <Knopf art="haupt" disabled={grund.trim() === '' || oeffnen.isPending} onClick={() => oeffnen.mutate()}>Öffnen</Knopf>
        <Knopf onClick={() => setOffen(false)}>Abbrechen</Knopf>
      </div>
    </Karte>
  )
}

function Kennzahlentabelle({ daten }: { daten: Jahr['nachweis']['ergebnis'] }) {
  const feld = ({ nr, betrag }: { nr: number; betrag: number }) => (
    <td className="py-2 pl-3 text-right align-top tabular-nums">
      <span className="block text-sm text-ink-muted">{nr}</span>
      <span className={betrag === 0 ? 'text-ink-muted' : 'font-semibold'}>{euro(betrag)}</span>
    </td>
  )
  return (
    <table className="w-full">
      <caption className="pb-1 text-left text-sm text-ink-muted">Kennzahlen im Formular E&nbsp;1kv</caption>
      <thead>
        <tr className="border-b border-line text-sm text-ink-muted">
          <th className="py-2 text-left font-normal"><span className="sr-only">Art</span></th>
          <th className="py-2 pl-3 text-right font-normal">mit KESt-Abzug</th>
          <th className="py-2 pl-3 text-right font-normal">ohne KESt-Abzug</th>
        </tr>
      </thead>
      <tbody>
        {kennzahlen(daten).map((k) => (
          <tr key={k.zeile} className="border-b border-line last:border-b-0">
            <th scope="row" className="py-2 text-left align-bottom font-normal">{k.zeile}</th>
            {feld(k.mit)}
            {feld(k.ohne)}
          </tr>
        ))}
      </tbody>
    </table>
  )
}

function Veraeusserungen({ titel, liste }: { titel: string; liste: Veraeusserung[] }) {
  if (liste.length === 0) return null
  return (
    <section className="grid grid-cols-1 gap-3">
      <h2>{titel}</h2>
      <Karte className="overflow-hidden">
        <ul>
          {liste.map((v) => {
            const frei = v.teile.every((t) => t.behandlung === 'Steuerfrei')
            return (
              <li key={v.vorgangId} className="border-b border-line last:border-b-0">
                <Link to="/vorgaenge/$id" params={{ id: v.vorgangId }} className="flex items-center gap-x-4 px-4 py-3 text-ink no-underline hover:bg-sunken hover:text-ink sm:px-5">
                  <span className="grid min-w-0 flex-1 gap-0.5">
                    <span className="flex flex-wrap items-center gap-x-1.5 font-medium tabular-nums">
                      {menge(v.menge)} <CoinName symbol={v.symbol} />{v.nachSymbol ? <> → <CoinName symbol={v.nachSymbol} /></> : null}
                    </span>
                    <span className="text-sm text-ink-muted tabular-nums">{datum(v.tag)}, {v.walletname}</span>
                  </span>
                  <span className="grid justify-items-end text-right tabular-nums">
                    <span>{v.erloes === null ? 'Kurs fehlt' : euro(v.erloes)}</span>
                    <span className="text-sm text-ink-muted">{frei ? 'steuerfrei' : v.gewinn === null ? 'Gewinn offen' : `${v.gewinn < 0 ? 'Verlust' : 'Gewinn'} ${euro(Math.abs(v.gewinn))}`}</span>
                  </span>
                  <ChevronRight aria-hidden="true" className="size-5 shrink-0 text-ink-faint" />
                </Link>
              </li>
            )
          })}
        </ul>
      </Karte>
    </section>
  )
}

const Klappe = ({ titel, children }: { titel: string; children: ReactNode }) => (
  <details className="group min-w-0">
    <summary className="flex min-h-11 w-fit items-center gap-1.5 rounded-control font-medium text-ink-muted hover:text-ink">
      <ChevronRight aria-hidden="true" className="size-4 transition-transform group-open:rotate-90" />
      {titel}
    </summary>
    <div className="mt-2">{children}</div>
  </details>
)

function Bestand({ jahr, zeilen }: { jahr: number; zeilen: Bestandszeile[] }) {
  if (zeilen.length === 0) return <p>Es war nichts da.</p>
  return (
    <Karte className="overflow-hidden">
      <ul>
        {zeilen.map((z) => (
          <li key={`${z.symbol}-${z.walletname}-${z.topf}`} className="flex flex-wrap items-center gap-x-4 gap-y-1 border-b border-line px-4 py-2.5 last:border-b-0 sm:px-5">
            <span className="flex min-w-0 flex-1 flex-wrap items-center gap-x-2 gap-y-1"><CoinName symbol={z.symbol} className="font-medium" /><span className="text-ink-muted">{z.walletname}</span><TopfMarke topf={z.topf} /></span>
            <span className="text-right tabular-nums">
              {z.anfang === z.ende ? menge(z.ende) : <><span className="text-ink-muted">{menge(z.anfang)} →</span> {menge(z.ende)}</>}
            </span>
          </li>
        ))}
      </ul>
      <p className="border-t border-line px-4 py-2.5 text-sm text-ink-muted sm:px-5">Mit Pfeil: Menge am 01.01.{jahr} → 31.12.{jahr}. Sonst war es am Anfang und am Ende gleich viel.</p>
    </Karte>
  )
}

function Fassungen({ person, jahr, liste }: { person: string; jahr: number; liste: Fassung[] }) {
  return (
    <section className="grid grid-cols-1 gap-3">
      <h2>Frühere Fassungen</h2>
      {liste.map((f) => (
        <Karte key={f.fassung} className="flex flex-wrap items-center justify-between gap-x-6 gap-y-3 p-4 sm:px-5">
          <div className="min-w-0">
            <p className="font-medium">Fassung {f.fassung} vom {datumUhrzeit(f.zeit)}</p>
            <p className="text-sm text-ink-muted tabular-nums">Steuer {euro(f.ergebnis.offeneSteuer)}{f.geoeffnet ? `. Geöffnet am ${datumUhrzeit(f.geoeffnet)}: „${f.grund}“` : null}</p>
          </div>
          <Dateien person={person} jahr={jahr} fassung={f.fassung} />
        </Karte>
      ))}
    </section>
  )
}
