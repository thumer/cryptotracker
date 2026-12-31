import { useQuery } from '@tanstack/react-query'
import { getRouteApi, Link, useCanGoBack, useRouter } from '@tanstack/react-router'
import { ArrowLeft } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { herkunftBestandAbfrage, herkunftVorgangAbfrage } from '../api/abfragen.ts'
import type { Behandlung, Ergebnisteil, Flussbild as Bild, Herkunft } from '../api/typen.ts'
import { Fehler, Karte, knopfAussehen, Laedt, TopfMarke, Umschalter, Zahl } from '../ui/Bausteine.tsx'
import { datum, euro, menge } from '../ui/format.ts'
import { artText, ohneWahlText, steuerText, zweckText } from '../vorgaenge/texte.ts'
import { MengenText } from '../vorgaenge/VorgaengeSeite.tsx'
import { Blockchain } from './Blockchain.tsx'
import { Flussbild, type Hier } from './Flussbild.tsx'
import { Gegenwallet } from './Gegenwallet.tsx'
import { Schritte } from './Schritte.tsx'

const bestandRoute = getRouteApi('/herkunft')
const vorgangRoute = getRouteApi('/vorgaenge/$id')

/** Woher die Coins stammen, die heute in einem Wallet liegen. */
export function BestandHerkunftSeite() {
  const abfrage = useQuery(herkunftBestandAbfrage(bestandRoute.useSearch()))
  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  const { symbol, menge: wieViel, platz, einstand, person } = abfrage.data
  return (
    <Aufbau
      herkunft={abfrage.data} zurueck="Bestand"
      knopf={platz ? <Link to="/planen" search={{ wallet: platz.wallet, symbol }} className={knopfAussehen()}>Verkauf planen</Link> : null}
      titel={<span className="tabular-nums">{menge(wieViel)} {symbol}</span>}
      unter={<>{person}: {platz ? <><Link to="/wallet" search={{ wallet: platz.wallet, symbol }}>{platz.walletname}</Link> <TopfMarke topf={platz.topf} /></> : null}</>}
      zahlen={
        <>
          <Zahl titel="Wert heute" wert={platz?.wert == null ? 'kein Kurs' : euro(platz.wert)} />
          <Zahl titel="Ursprünglich eingesetzt" wert={euro(einstand)} />
          {platz?.topf === 'Altbestand' ? (
            <Zahl titel="Steuer bei Verkauf" wert="keine" zusatz="Altbestand, gesperrt" />
          ) : platz ? (
            <>
              <Zahl titel="Steuerliche Kosten" wert={platz.kosten === null ? 'offen' : euro(platz.kosten)} />
              <Zahl titel="Steuer bei Verkauf" wert={platz.steuer === null ? 'offen' : euro(platz.steuer)} zusatz="27,5 % vom Gewinn" />
            </>
          ) : null}
        </>
      }
    />
  )
}

/** Ein Vorgang und der Weg genau der Coins, um die es dabei ging. */
export function VorgangSeite() {
  const { id } = vorgangRoute.useParams()
  const abfrage = useQuery(herkunftVorgangAbfrage(id))
  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  const { vorgang, einstand, teile } = abfrage.data
  if (!vorgang) return null
  const verkauft = vorgang.art === 'Verkauf' || vorgang.art === 'Zahlung'
  return (
    <Aufbau
      herkunft={abfrage.data} zurueck="Vorgänge"
      knopf={
        vorgang.waehlbar ? (
          <span className="grid justify-items-start gap-1 sm:justify-items-end">
            <Link to="/vorgaenge/$id/zuordnen" params={{ id: vorgang.id }} className={knopfAussehen()}>Andere Coins wählen</Link>
            <span className="text-sm text-ink-muted">{vorgang.festgelegt ? 'Von dir festgelegt' : 'Automatisch gewählt'}</span>
          </span>
        ) : vorgang.ohneWahl && vorgang.vonSymbol ? (
          <p className="max-w-72 text-sm text-ink-muted sm:text-right">
            <span className="block font-medium text-ink">Keine Coins zu wählen</span>
            {ohneWahlText(vorgang.ohneWahl, vorgang.vonSymbol, vorgang.walletname)}
          </p>
        ) : null
      }
      titel={artText[vorgang.art]}
      unter={
        <>
          {zweckText[vorgang.art] ? <span className="rounded-control border border-line-strong px-2 text-sm font-medium text-ink">{zweckText[vorgang.art]}</span> : null}
          <span className="tabular-nums">{datum(vorgang.tag)}</span>
          <span className="inline-flex flex-wrap items-center gap-x-2 font-medium text-ink tabular-nums"><MengenText zeile={vorgang} /></span>
          <span>
            {vorgang.person}: {vorgang.walletname}
            {vorgang.nachWalletname ? ` → ${vorgang.nachPerson === vorgang.person ? '' : `${vorgang.nachPerson}: `}${vorgang.nachWalletname}` : null}
          </span>
        </>
      }
      zahlen={
        <>
          {vorgang.wertEur !== null ? <Zahl titel={verkauft ? 'Erlös' : vorgang.art === 'Kauf' ? 'Bezahlt' : 'Marktwert'} wert={euro(vorgang.wertEur)} /> : null}
          {vorgang.art !== 'Kauf' ? <Zahl titel="Ursprünglich eingesetzt" wert={euro(einstand)} /> : null}
          {vorgang.gewinn !== null ? <Zahl titel={vorgang.gewinn < 0 ? 'Steuerlicher Verlust' : 'Steuerlicher Gewinn'} wert={euro(vorgang.gewinn)} /> : null}
        </>
      }
      vorher={<>
        {steuerText[vorgang.art] ? <p className="max-w-3xl text-ink-muted">{steuerText[vorgang.art]}{vorgang.notiz ? <> In den eingelesenen Daten steht dazu: „{vorgang.notiz}“.</> : null}</p> : null}
        <Blockchain vorgang={vorgang} />
        {vorgang.gegenwallet ? <Gegenwallet key={`${vorgang.id}-${vorgang.gegenwallet.wallet}`} vorgang={vorgang} genannt={vorgang.gegenwallet} /> : null}
      </>}
      dazu={teile.length > 0 ? <Teile teile={teile} symbol={vorgang.vonSymbol ?? ''} /> : null}
    />
  )
}

export function Zurueck({ sonst }: { sonst: 'Bestand' | 'Vorgänge' }) {
  const router = useRouter()
  const kannZurueck = useCanGoBack()
  return (
    <button
      type="button" onClick={() => (kannZurueck ? router.history.back() : void router.navigate({ to: sonst === 'Bestand' ? '/' : '/vorgaenge' }))}
      className="-ml-2 inline-flex min-h-11 items-center gap-1.5 rounded-control px-2 text-ink-muted hover:text-ink"
    >
      <ArrowLeft aria-hidden="true" className="size-4" />
      {kannZurueck ? 'Zurück' : sonst}
    </button>
  )
}

/** Derselbe Weg wahlweise als Bild oder zum Lesen. */
export function Wegansicht({ bild, angaben, hier }: { bild: Bild; angaben: Herkunft['angaben']; hier?: Hier | undefined }) {
  // Am Handy ist die Liste leichter zu lesen als ein breites Bild.
  const [ansicht, setAnsicht] = useState<'bild' | 'schritte'>(() => (window.matchMedia('(min-width: 48rem)').matches ? 'bild' : 'schritte'))
  const vorgang = hier && 'vorgang' in hier ? hier.vorgang : undefined
  // Ein langer Weg darf über den Seitenrand hinaus, damit man ihn möglichst auf einen Blick sieht.
  const breit = Math.max(...bild.stationen.map((s) => s.spalte)) >= 6
  return (
    <section aria-label="Weg der Coins" className="grid grid-cols-1 gap-3">
      <Umschalter titel="Darstellung" wert={ansicht} onWahl={setAnsicht} wahl={[{ wert: 'bild', text: 'Bild' }, { wert: 'schritte', text: 'Schritt für Schritt' }]} />
      <Karte className={ansicht === 'bild' && breit ? 'lg:mx-[calc(50%-50vw+2rem)]' : undefined}>{ansicht === 'bild' ? <Flussbild key={JSON.stringify(hier)} bild={bild} angaben={angaben} hier={hier} /> : <Schritte bild={bild} angaben={angaben} hier={vorgang} />}</Karte>
    </section>
  )
}

function Aufbau({ herkunft, zurueck, knopf, titel, unter, zahlen, vorher, dazu }: { herkunft: Herkunft; zurueck: 'Bestand' | 'Vorgänge'; knopf: ReactNode; titel: ReactNode; unter: ReactNode; zahlen: ReactNode; vorher?: ReactNode; dazu?: ReactNode }) {
  return (
    <div className="grid grid-cols-1 gap-6">
      <div>
        <Zurueck sonst={zurueck} />
        <div className="mt-1 flex flex-wrap items-start justify-between gap-3">
          <div>
            <h1>{titel}</h1>
            <div className="mt-1.5 flex flex-wrap items-center gap-x-3 gap-y-1 text-ink-muted">{unter}</div>
          </div>
          {knopf}
        </div>
      </div>
      <dl className="grid grid-cols-2 gap-x-10 gap-y-4 sm:flex sm:flex-wrap">{zahlen}</dl>
      <p className="max-w-3xl text-lg">{herkunft.saetze.join(' ')}</p>
      {vorher}
      {herkunft.bild.faeden.length > 0 ? <Wegansicht bild={herkunft.bild} angaben={herkunft.angaben} hier={herkunft.vorgang ? { vorgang: herkunft.vorgang.id } : undefined} /> : null}
      {dazu}
      {herkunft.vorgang?.notiz && !steuerText[herkunft.vorgang.art] ? <p className="text-sm break-words text-ink-muted">Text aus dem Import: {herkunft.vorgang.notiz}</p> : null}
    </div>
  )
}

const behandlungstext: Record<Behandlung, string> = {
  Kryptoeinkunft: 'steuerpflichtig, 27,5 %',
  Spekulation: 'Spekulation, innerhalb eines Jahres',
  Steuerfrei: 'steuerfrei',
}

/** Welche Coins genommen wurden und was das steuerlich heißt. */
function Teile({ teile, symbol }: { teile: Ergebnisteil[]; symbol: string }) {
  const betrag = (wert: number | null) => (wert === null ? 'Kurs fehlt' : euro(wert))
  return (
    <section>
      <h2 className="mb-2">Welche Coins genommen wurden</h2>
      <Karte className="overflow-x-auto">
        <table className="w-full min-w-[44rem] text-[0.9375rem]">
          <thead className="text-left text-sm text-ink-muted">
            <tr className="border-b border-line [&>th]:px-4 [&>th]:py-2.5 [&>th]:font-medium">
              <th scope="col">Angeschafft</th>
              <th scope="col">Topf</th>
              <th scope="col" className="text-right">Menge {symbol}</th>
              <th scope="col" className="text-right">Erlös</th>
              <th scope="col" className="text-right">Kosten</th>
              <th scope="col" className="text-right">Gewinn</th>
              <th scope="col">Steuer</th>
            </tr>
          </thead>
          <tbody>
            {teile.map((t, i) => (
              <tr key={i} className="border-b border-line tabular-nums last:border-b-0 [&>td]:px-4 [&>td]:py-2.5">
                <td>{datum(t.angeschafft)}</td>
                <td><TopfMarke topf={t.topf} /></td>
                <td className="text-right">{menge(t.menge)}</td>
                <td className="text-right">{betrag(t.erloes)}</td>
                <td className="text-right">{betrag(t.kosten)}</td>
                <td className="text-right">{betrag(t.gewinn)}</td>
                <td>{behandlungstext[t.behandlung]}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </Karte>
    </section>
  )
}
