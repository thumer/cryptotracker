import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query'
import { getRouteApi, Link } from '@tanstack/react-router'
import { Trash2 } from 'lucide-react'
import { useMemo, useState } from 'react'
import { bestandAbfrage, merkePlan, planAbfrage, verwerfePlan, vormerkungenAbfrage } from '../api/abfragen.ts'
import type { Bestand, Plan, Planauftrag, Platz, Vormerkungsansicht } from '../api/typen.ts'
import { Auswahl as Auswahlfeld, CoinName, eingabefeld, Fehler, Hinweis, Karte, Knopf, knopfAussehen, Laedt, TopfMarke, Zahlenfeld } from '../ui/Bausteine.tsx'
import { cx } from '../ui/cx.ts'
import { datum, euro, menge } from '../ui/format.ts'
import { useVerzoegert } from '../ui/verzoegert.ts'
import { ausPosten, offen, teile, type Auswahl } from '../zuordnen/auswahl.ts'
import { PostenAuswahl } from '../zuordnen/PostenAuswahl.tsx'

const route = getRouteApi('/planen')

interface Ort {
  schluessel: string
  person: string
  wallet: string
  walletname: string
  symbol: string
  kurs: number | null
  frei: number
  gesperrt: number
}

/** Ein Coin in einem Wallet; der Neubestand ist frei, der Altbestand gesperrt. */
function orte(bestand: Bestand): Ort[] {
  return bestand.personen.flatMap((p) => p.coins.flatMap((c) => {
    const jeWallet = new Map<string, Platz[]>()
    for (const platz of c.plaetze) jeWallet.set(platz.wallet, [...(jeWallet.get(platz.wallet) ?? []), platz])
    return [...jeWallet].map(([wallet, plaetze]) => {
      const liegt = (topf: Platz['topf']) => plaetze.find((x) => x.topf === topf)?.menge ?? 0
      return {
        schluessel: `${wallet}|${c.symbol}`, person: p.person, wallet, walletname: plaetze[0]!.walletname, symbol: c.symbol, kurs: c.kurs,
        frei: liegt('Neubestand'), gesperrt: liegt('Altbestand'),
      }
    })
  }))
}

export function PlanenSeite() {
  const abfrage = useQuery(bestandAbfrage)
  const suche = route.useSearch()
  const navigate = route.useNavigate()
  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />

  const alle = orte(abfrage.data)
  const wertvollster = alle.filter((o) => o.frei > 0).sort((a, b) => b.frei * (b.kurs ?? 0) - a.frei * (a.kurs ?? 0))[0]
  const ort = alle.find((o) => o.wallet === suche.wallet && o.symbol === suche.symbol) ?? wertvollster ?? alle[0]
  if (!ort) return <p>Es ist noch kein Bestand da.</p>
  const waehle = (o: Ort | undefined) => { if (o) void navigate({ search: { wallet: o.wallet, symbol: o.symbol }, replace: true }) }

  const personen = [...new Set(alle.map((o) => o.person))]
  const coins = [...new Set(alle.filter((o) => o.person === ort.person).map((o) => o.symbol))]
  const beste = (passt: (o: Ort) => boolean) => alle.filter(passt).sort((a, b) => b.frei - a.frei)[0]

  return (
    <div className="grid grid-cols-1 gap-6">
      <div>
        <h1>Verkauf planen</h1>
        <p className="mt-1.5 text-ink-muted">Rechnet nur vor. Hier wird nichts verkauft und nichts gebucht.</p>
      </div>
      <div className="grid grid-cols-2 gap-3 sm:flex">
        <Auswahlfeld titel="Person" wert={ort.person} wahl={personen.map((p) => ({ wert: p, text: p }))}
          onWahl={(p) => waehle(beste((o) => o.person === p && o.symbol === ort.symbol) ?? alle.find((o) => o.person === p))} />
        <Auswahlfeld titel="Coin" wert={ort.symbol} wahl={coins.map((c) => ({ wert: c, text: c }))}
          onWahl={(c) => waehle(beste((o) => o.person === ort.person && o.symbol === c))} />
        <div className="max-sm:col-span-2 max-sm:grid">
          <Auswahlfeld titel="Liegt in" wert={ort.schluessel} onWahl={(s) => waehle(alle.find((o) => o.schluessel === s))}
            wahl={alle.filter((o) => o.person === ort.person && o.symbol === ort.symbol).map((o) => ({
              wert: o.schluessel, text: `${o.walletname} (${menge(o.frei + o.gesperrt)})`,
            }))} />
        </div>
      </div>
      <Rechnung key={ort.schluessel} ort={ort} />
      <Vormerkungen />
    </div>
  )
}

function Rechnung({ ort }: { ort: Ort }) {
  const { symbol, wallet } = ort
  const [gesperrt, setGesperrt] = useState(true)
  const [wieViel, setWieViel] = useState<number | null>(ort.frei > 0 ? ort.frei : null)
  const [kurs, setKurs] = useState(ort.kurs)
  // null: Es gilt die automatische Auswahl, die der Server liefert.
  const [eigene, setEigene] = useState<Auswahl | null>(null)
  const [notiz, setNotiz] = useState('')

  const vollstaendig = eigene === null || (wieViel !== null && offen(eigene, wieViel) === 0)
  const auftrag = useMemo<Planauftrag>(() => ({
    wallet, symbol, menge: wieViel ?? 0, kurs: kurs ?? 0, altbestandFreigegeben: !gesperrt, ...(eigene && vollstaendig ? { teile: teile(eigene) } : {}),
  }), [wallet, symbol, wieViel, kurs, gesperrt, eigene, vollstaendig])
  const ruhig = useVerzoegert(auftrag)
  const rechenbar = ruhig.menge > 0 && ruhig.kurs > 0
  const abfrage = useQuery({ ...planAbfrage(ruhig), enabled: rechenbar && vollstaendig, placeholderData: keepPreviousData })
  const plan = abfrage.data
  const merken = useMutation({ mutationFn: () => merkePlan(auftrag, notiz), onSuccess: () => setNotiz('') })

  const frei = gesperrt ? ort.frei : ort.frei + ort.gesperrt
  const setzeMenge = (m: number | null) => { setWieViel(m); setEigene(null) }
  const setzeSperre = (zu: boolean) => {
    setGesperrt(zu)
    setEigene(null)
    if (zu && wieViel !== null && wieViel > ort.frei) setWieViel(ort.frei > 0 ? ort.frei : null)
  }

  return (
    <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-[minmax(0,1fr)_21rem]">
      <div className="grid grid-cols-1 gap-5">
        <div className="grid gap-4 sm:grid-cols-2">
          <div>
            <label className="grid gap-1.5 font-medium">
              Wie viel?
              <Zahlenfeld wert={wieViel} onWert={setzeMenge} einheit={symbol} placeholder="0" />
            </label>
            <div className="mt-1.5 flex flex-wrap items-center gap-x-1 text-sm text-ink-muted">
              <Knopf art="leise" groesse="klein" disabled={frei === 0} onClick={() => setzeMenge(frei)}>Alles</Knopf>
              <Knopf art="leise" groesse="klein" disabled={frei === 0} onClick={() => setzeMenge(Number((frei / 2).toPrecision(8)))}>Hälfte</Knopf>
              <span className="tabular-nums">{menge(frei)} frei{gesperrt && ort.gesperrt > 0 ? `, ${menge(ort.gesperrt)} gesperrt` : null}</span>
            </div>
          </div>
          <div>
            <label className="grid gap-1.5 font-medium">
              Kurs je {symbol}
              <Zahlenfeld wert={kurs} onWert={setKurs} einheit="€" format={(k) => menge(Number(k.toPrecision(8)))} placeholder="0" />
            </label>
            {ort.kurs !== null && kurs !== ort.kurs ? (
              <Knopf art="leise" groesse="klein" className="mt-1.5" onClick={() => setKurs(ort.kurs)}>Kurs von heute nehmen</Knopf>
            ) : (
              <p className="mt-3 text-sm text-ink-muted">{ort.kurs === null ? 'Für diesen Coin gibt es keinen aktuellen Kurs.' : 'Kurs von heute'}</p>
            )}
          </div>
        </div>
        {ort.frei === 0 && gesperrt ? (
          <Hinweis>Hier liegt nur Altbestand, und der ist gesperrt. Zum Durchrechnen musst du ihn unten freigeben.</Hinweis>
        ) : null}
        {plan && plan.fehlmenge > 0 && vollstaendig && rechenbar ? (
          <Hinweis art="warnung">
            Davon {plan.fehlmenge === 1 ? 'ist' : 'sind'} {menge(plan.fehlmenge)} {symbol} nicht frei.
            {plan.gesperrt > 0 ? ' Der Altbestand bleibt gesperrt, bis du ihn selbst freigibst.' : ' So viel liegt hier nicht.'}
          </Hinweis>
        ) : null}
        <section className="grid grid-cols-1 gap-3">
          <h2>Diese Coins gehen</h2>
          {plan && wieViel !== null ? (
            <PostenAuswahl
              symbol={symbol} gesucht={wieViel} alle={plan.posten} auswahl={eigene ?? ausPosten(plan.posten, 'gewaehlt')} onAuswahl={setEigene}
              gesperrt={ort.gesperrt > 0 ? gesperrt : null} onSperre={setzeSperre}
            />
          ) : ort.gesperrt > 0 && gesperrt ? (
            <Knopf className="w-fit" onClick={() => { setGesperrt(false); setWieViel(ort.gesperrt) }}>Altbestand zum Rechnen freigeben</Knopf>
          ) : (
            <p className="text-ink-muted">Bitte Menge und Kurs eingeben.</p>
          )}
        </section>
      </div>

      <div className="grid grid-cols-1 gap-4 lg:sticky lg:top-20">
        <Karte className="p-4 sm:p-5">
          {!vollstaendig ? (
            <p className="text-ink-muted">Sobald die ganze Menge verteilt ist, steht hier das Ergebnis.</p>
          ) : !rechenbar ? (
            <p className="text-ink-muted">Hier steht dann, was dir bleibt.</p>
          ) : abfrage.isError ? (
            <Fehler fehler={abfrage.error} />
          ) : plan ? (
            <Ergebnis plan={plan} blass={abfrage.isPlaceholderData} />
          ) : (
            <Laedt />
          )}
        </Karte>
        <label className="grid gap-1.5 font-medium">
          Notiz (freiwillig)
          <input value={notiz} onChange={(e) => setNotiz(e.target.value)} className={cx(eingabefeld, 'font-normal')} />
        </label>
        {merken.error ? <Fehler fehler={merken.error} /> : null}
        <div>
          <Knopf art="haupt" disabled={!vollstaendig || !rechenbar || !plan || plan.fehlmenge > 0 || abfrage.isPlaceholderData || auftrag !== ruhig || merken.isPending} onClick={() => merken.mutate()}>
            Planung merken
          </Knopf>
          <p className="mt-1.5 text-sm text-ink-muted">Nach dem Verkauf schlägt dir der Cryptotracker dann genau diese Coins vor.</p>
        </div>
      </div>
    </div>
  )
}

function Ergebnis({ plan, blass }: { plan: Plan; blass: boolean }) {
  const zeile = (titel: string, wert: string, fett = false) => (
    <div className="flex items-baseline justify-between gap-4">
      <dt className={fett ? 'font-medium' : 'text-ink-muted'}>{titel}</dt>
      <dd className={cx('text-right tabular-nums', fett && 'font-semibold')}>{wert}</dd>
    </div>
  )
  const alt = plan.teile.filter((t) => t.topf === 'Altbestand')
  return (
    <div aria-live="polite" className={cx('transition-opacity', blass && 'opacity-60')}>
      <p className="text-ink-muted">Nach Steuer bleiben dir</p>
      <p className="text-3xl font-semibold tracking-tight tabular-nums">{plan.bleibt === null ? 'offen' : euro(plan.bleibt)}</p>
      <dl className="mt-4 grid gap-1.5 text-[0.9375rem]">
        {zeile('Erlös', euro(plan.erloes))}
        {zeile('Steuerliche Kosten', plan.kosten === null ? 'offen' : euro(plan.kosten))}
        {alt.length > 0 ? zeile('Davon steuerfreier Erlös', euro(alt.reduce((s, t) => s + (t.erloes ?? 0), 0))) : null}
        {zeile(plan.gewinn !== null && plan.gewinn < 0 ? 'Steuerlicher Verlust' : 'Steuerpflichtiger Gewinn', plan.gewinn === null ? 'offen' : euro(plan.gewinn))}
        {zeile('Steuer (27,5 %)', plan.steuer === null ? 'offen' : euro(plan.steuer), true)}
      </dl>
      {plan.imJahrBisher !== 0 && plan.zusaetzlicheSteuer !== null ? (
        <p className="mt-3 text-sm text-ink-muted tabular-nums">
          {plan.jahr} gibt es schon {plan.imJahrBisher < 0 ? 'einen Verlust' : 'einen Gewinn'} von {euro(Math.abs(plan.imJahrBisher))}. Zusammen gerechnet kostet dieser Verkauf {euro(plan.zusaetzlicheSteuer)} Steuer.
        </p>
      ) : null}
      {plan.nurHerkunft ? (
        <p className="mt-3 text-sm text-ink-muted">
          Im Neubestand gilt der Durchschnittspreis aller Coins in diesem Wallet. Kommen sie vor dem Verkauf auf eine Börse, wo schon welche liegen, ändert er sich.
        </p>
      ) : null}
      <p className="mt-3 text-sm text-ink-muted">Ohne Gebühr der Börse.</p>
    </div>
  )
}

function Vormerkungen() {
  const abfrage = useQuery(vormerkungenAbfrage)
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  if (!abfrage.data?.length) return null
  return (
    <section className="grid grid-cols-1 gap-3">
      <h2>Gemerkte Planungen</h2>
      {abfrage.data.map((v) => <Eintrag key={v.vormerkung.id} ansicht={v} />)}
    </section>
  )
}

function Eintrag({ ansicht: { vormerkung: v, person, walletname, tag, passenderVorgang } }: { ansicht: Vormerkungsansicht }) {
  const verwerfen = useMutation({ mutationFn: () => verwerfePlan(v.id) })
  return (
    <Karte className="flex flex-wrap items-center justify-between gap-x-6 gap-y-3 p-4 sm:px-5">
      <div className="min-w-0">
        <p className="flex flex-wrap items-center gap-x-2 font-medium tabular-nums">
          {menge(v.menge)} <CoinName symbol={v.symbol} /> zu {euro(v.kurs)} {v.altbestandFreigegeben ? <TopfMarke topf="Altbestand" /> : null}
        </p>
        <p className="text-sm text-ink-muted">Geplant am {datum(tag)}, {person}: {walletname}{v.notiz ? `. „${v.notiz}“` : null}</p>
        <p className="text-sm text-ink-muted tabular-nums">Erlös {euro(v.erloes)}, Steuer {v.steuer === null ? 'offen' : euro(v.steuer)}</p>
        {verwerfen.error ? <Fehler fehler={verwerfen.error} /> : null}
      </div>
      <div className="flex flex-wrap gap-2">
        {passenderVorgang ? (
          <Link to={passenderVorgang.waehlbar ? '/vorgaenge/$id/zuordnen' : '/vorgaenge/$id'} params={{ id: passenderVorgang.id }} className={knopfAussehen('neben')}>
            Verkauf vom {datum(passenderVorgang.tag)} ansehen
          </Link>
        ) : null}
        <Knopf disabled={verwerfen.isPending} onClick={() => verwerfen.mutate()}>
          <Trash2 aria-hidden="true" className="size-4" />
          Verwerfen
        </Knopf>
      </div>
    </Karte>
  )
}
