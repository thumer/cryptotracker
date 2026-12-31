import { Link } from '@tanstack/react-router'
import { ArrowRightLeft, CircleHelp, Coins, Gift, HandCoins, Link2, LogOut, MapPin, MoveRight, ShoppingCart, UserRound, X, type LucideIcon } from 'lucide-react'
import { useLayoutEffect, useMemo, useRef, useState } from 'react'
import type { Fadenschritt, Herkunft, Flussbild as Bild, Station, StationArt } from '../api/typen.ts'
import { CoinName, TopfMarke } from '../ui/Bausteine.tsx'
import { coinFarbe } from '../ui/coins.ts'
import { cx } from '../ui/cx.ts'
import { anzahl, datum, euro, menge, mengeKurz, zeitraum } from '../ui/format.ts'
import { band, kastenbreite, ohneWinzige, ordneAn } from './anordnung.ts'
import { Angaben } from './Angaben.tsx'
import { artZweck, stationTitel } from './texte.ts'

const zeichen: Record<StationArt, LucideIcon> = {
  Kauf: ShoppingCart, Zugang: Gift, Unbelegt: CircleHelp, Tausch: ArrowRightLeft, Transfer: MoveRight,
  Uebergabe: UserRound, Heute: MapPin, Verkauf: HandCoins, Zahlung: Coins, Abgang: LogOut,
}

/** Bei Kauf und Ziel steht dazu, wie viele Euro darin stecken. */
const zeigtEuro = (s: Station) => (s.art === 'Kauf' || s.art === 'Heute' || s.art === 'Verkauf' || s.art === 'Zahlung') && s.einstand > 0
/** Was im Bild hervorgehoben ist. */
export type Hier = { vorgang: string } | { wallet: string; symbol: string }
const istHier = (s: Station, hier: Hier | undefined) =>
  hier !== undefined && ('vorgang' in hier ? s.vorgaenge.includes(hier.vorgang) : s.wallet === hier.wallet && s.symbol === hier.symbol)

const kastenhoehe = (s: Station) => (zeigtEuro(s) ? 112 : 92) + (artZweck(s.art, s.person) ? 18 : 0)
const rand = 12

type Auswahl = { art: 'station'; id: string } | { art: 'faden'; nummer: number } | null

/**
 * Der Weg als Bild: links der Kauf, rechts das Ziel. Geht es um einen Vorgang oder ein Wallet (`hier`), ist das hervorgehoben, und der Weg läuft danach bis heute weiter. Jeder Faden sind dieselben Coins von Anfang bis Ende,
 * so breit wie die eingesetzten Euro und in der Farbe des Coins, in dem sie gerade stecken.
 */
export function Flussbild({ bild: ganz, angaben, hier }: { bild: Bild; angaben: Herkunft['angaben']; hier?: Hier | undefined }) {
  const [vollstaendig, setVollstaendig] = useState(false)
  const kurz = useMemo(() => ohneWinzige(ganz), [ganz])
  const bild = vollstaendig ? ganz : kurz.bild
  const halter = useRef<HTMLDivElement>(null)
  const [verfuegbar, setVerfuegbar] = useState(0)
  const [zeiger, setZeiger] = useState<Auswahl>(null)
  const [fest, setFest] = useState<string | null>(null)

  useLayoutEffect(() => {
    const element = halter.current
    if (!element) return
    const messen = () => setVerfuegbar(element.clientWidth - 2 * rand)
    messen()
    const beobachter = new ResizeObserver(messen)
    beobachter.observe(element)
    return () => beobachter.disconnect()
  }, [])

  const plan = useMemo(() => ordneAn(bild, verfuegbar, kastenhoehe), [bild, verfuegbar])

  const auswahl = useMemo<Auswahl>(() => zeiger ?? (fest ? { art: 'station', id: fest } : null), [zeiger, fest])
  const hell = useMemo(() => {
    if (!auswahl) return null
    if (auswahl.art === 'faden') return new Set([auswahl.nummer])
    return new Set(bild.faeden.flatMap((f, i) => (f.schritte.some((s) => s.stationId === auswahl.id) ? [i] : [])))
  }, [auswahl, bild])
  const helleStationen = useMemo(() => (hell ? new Set([...hell].flatMap((i) => bild.faeden[i]!.schritte.map((s) => s.stationId))) : null), [hell, bild])

  const symbole = [...new Set(bild.stationen.map((s) => s.symbol))]
  const wechsel = [...new Set(plan.stuecke.filter((s) => s.vonSymbol !== s.nachSymbol).map((s) => `${s.vonSymbol}|${s.nachSymbol}|${s.punkte[0]!.x}|${s.punkte.at(-1)!.x}`))]
  const gewaehlt = bild.stationen.find((s) => s.id === fest)
  const faden = zeiger?.art === 'faden' ? bild.faeden[zeiger.nummer] : undefined

  return (
    <div className="grid grid-cols-1 gap-4">
      <div className="flex flex-wrap items-center gap-x-5 gap-y-1 px-4 pt-4 text-sm text-ink-muted sm:px-5">
        {symbole.map((s) => (
          <CoinName key={s} symbol={s} />
        ))}
        <span>Je breiter der Faden, desto mehr Euro stecken darin.</span>
        {hier ? <span className="inline-flex items-center gap-1.5"><span aria-hidden="true" className="size-3.5 rounded-sm border-2 border-accent bg-accent-soft" />{'vorgang' in hier ? 'Dieser Vorgang' : 'Dieses Wallet'}</span> : null}
        {kurz.weggelassen > 0 ? (
          <button type="button" onClick={() => { setVollstaendig(!vollstaendig); setFest(null); setZeiger(null) }} className="min-h-8 rounded-control text-accent underline underline-offset-3 hover:text-accent-hover">
            {vollstaendig ? 'Sehr kleine Wege weglassen' : `${anzahl(kurz.weggelassen, 'sehr kleiner Weg', 'sehr kleine Wege')} (zusammen ${euro(kurz.einstand)}) einblenden`}
          </button>
        ) : null}
      </div>

      <div ref={halter} className="overflow-x-auto pb-3" tabIndex={0} role="group" aria-label="Flussbild, seitlich verschiebbar">
        <div className="relative mx-auto" style={{ width: plan.breite + 2 * rand, height: plan.hoehe + 2 * rand }}>
          <svg aria-hidden="true" className="absolute inset-0" width={plan.breite + 2 * rand} height={plan.hoehe + 2 * rand} viewBox={`${-rand} ${-rand} ${plan.breite + 2 * rand} ${plan.hoehe + 2 * rand}`}>
            <defs>
              {wechsel.map((w) => {
                const [von, nach, x1, x2] = w.split('|') as [string, string, string, string]
                return (
                  <linearGradient key={w} id={`wechsel-${w}`} gradientUnits="userSpaceOnUse" x1={x1} x2={x2} y1="0" y2="0">
                    <stop offset="0.25" stopColor={coinFarbe(von)} />
                    <stop offset="0.75" stopColor={coinFarbe(nach)} />
                  </linearGradient>
                )
              })}
            </defs>
            {plan.stuecke.map((s) => {
              const d = band(s.punkte, Math.max(1.5, s.dicke - (s.dicke > 6 ? 1.5 : 0)))
              const farbe = s.vonSymbol === s.nachSymbol ? coinFarbe(s.vonSymbol) : `url("#wechsel-${s.vonSymbol}|${s.nachSymbol}|${s.punkte[0]!.x}|${s.punkte.at(-1)!.x}")`
              return (
                <g key={`${s.faden}-${s.schritt}`} onPointerEnter={() => setZeiger({ art: 'faden', nummer: s.faden })} onPointerLeave={() => setZeiger(null)}>
                  <path d={d} fill={farbe} className="transition-opacity" opacity={hell === null ? 0.5 : hell.has(s.faden) ? 0.85 : 0.1} />
                  <path d={band(s.punkte, Math.max(12, s.dicke))} fill="transparent" />
                </g>
              )
            })}
          </svg>
          {plan.kaesten.map(({ station, x, y, hoehe }) => (
            <Kasten
              key={station.id} station={station} hier={istHier(station, hier) ? (hier && 'vorgang' in hier ? 'dieser Vorgang' : 'dieses Wallet') : undefined} zumNachsehen={station.vorgaenge.some((v) => angaben[v]?.links.length || angaben[v]?.empfaenger)} blass={helleStationen !== null && !helleStationen.has(station.id)} gewaehlt={fest === station.id}
              ort={{ left: x + rand, top: y + rand, width: kastenbreite, height: hoehe }}
              onZeiger={(an) => setZeiger(an ? { art: 'station', id: station.id } : null)} onWahl={() => setFest(fest === station.id ? null : station.id)}
            />
          ))}
        </div>
      </div>

      <div aria-live="polite" className="min-h-12 border-t border-line px-4 py-3 text-[0.9375rem] sm:px-5">
        {faden ? (
          <p>
            <span className="font-medium tabular-nums">{euro(faden.einstand)}</span> eingesetzt am {datum(faden.schritte[0]!.tag)}, daraus wurden{' '}
            <span className="font-medium tabular-nums">
              {menge(faden.schritte.at(-1)!.menge)} {faden.schritte.at(-1)!.symbol}
            </span>
            . {faden.topf}, steuerlich angeschafft am {datum(faden.angeschafft)}.
          </p>
        ) : gewaehlt ? (
          <Einzelheiten key={gewaehlt.id} mitWallet={!hier || 'vorgang' in hier || !istHier(gewaehlt, hier)} angaben={angaben} station={gewaehlt} schritte={schritteIn(ganz, gewaehlt.id)} onZu={() => setFest(null)} />
        ) : (
          <p className="text-ink-muted">Auf einen Kasten klicken: Dann leuchten nur seine Coins, und hier erscheinen die Buchungen dahinter, mit Link zur Überweisung und zur Adresse, wo es sie gibt.</p>
        )}
      </div>
    </div>
  )
}

function Kasten({ station, hier, zumNachsehen, ort, blass, gewaehlt, onZeiger, onWahl }: {
  station: Station
  hier: string | undefined
  zumNachsehen: boolean
  ort: { left: number; top: number; width: number; height: number }
  blass: boolean
  gewaehlt: boolean
  onZeiger: (an: boolean) => void
  onWahl: () => void
}) {
  const Zeichen = zeichen[station.art]
  const ziel = station.art === 'Heute' || station.art === 'Verkauf' || station.art === 'Zahlung'
  return (
    <button
      type="button" aria-pressed={gewaehlt} onClick={onWahl} style={ort}
      onPointerEnter={(e) => e.pointerType === 'mouse' && onZeiger(true)} onPointerLeave={() => onZeiger(false)}
      className={cx(
        'absolute flex flex-col justify-center rounded-card border px-3 text-left text-sm shadow-sm transition-opacity', hier ? 'bg-accent-soft' : 'bg-surface',
        gewaehlt ? 'border-accent ring-2 ring-accent' : hier ? 'border-2 border-accent' : ziel ? 'border-ink-muted' : 'border-line-strong hover:border-ink-muted',
        blass && 'opacity-35',
      )}
    >
      <span className="flex items-center gap-1.5 text-ink-muted">
        <Zeichen aria-hidden="true" className="size-3.5 shrink-0" />
        <span className="truncate">{stationTitel(station)}</span>
        {hier ? <span className="sr-only">, {hier}</span> : null}
        {zumNachsehen ? <><Link2 aria-hidden="true" className="ml-auto size-3.5 shrink-0" /><span className="sr-only">, mit Link zur Blockchain</span></> : null}
      </span>
      {artZweck(station.art, station.person) ? <span className="truncate text-[0.8125rem] text-ink-muted">{artZweck(station.art, station.person)}</span> : null}
      <span className="flex items-center gap-1.5 text-base font-semibold tabular-nums">
        {mengeKurz(station.menge)} <CoinName symbol={station.symbol} />
      </span>
      {zeigtEuro(station) ? <span className="tabular-nums">{station.art === 'Kauf' ? `um ${euro(station.einstand)}` : `${euro(station.einstand)} eingesetzt`}</span> : null}
      <span className="truncate text-ink-muted">{station.walletname}</span>
      <span className="truncate text-[0.8125rem] text-ink-muted tabular-nums">{zeitraum(station.von, station.bis)}</span>
    </button>
  )
}

interface Buchung {
  vorgangId: string | null
  tag: string
  walletname: string
  symbol: string
  menge: number
}

/** Mehrere Fäden desselben Vorgangs sind eine Buchung. */
function schritteIn(bild: Bild, stationId: string): Buchung[] {
  const je = new Map<string | null, Buchung>()
  for (const s of bild.faeden.flatMap((f) => f.schritte).filter((x: Fadenschritt) => x.stationId === stationId)) {
    const b = je.get(s.vorgangId)
    if (b) b.menge += s.menge
    else je.set(s.vorgangId, { vorgangId: s.vorgangId, tag: s.tag, walletname: s.walletname, symbol: s.symbol, menge: s.menge })
  }
  return [...je.values()].sort((a, b) => a.tag.localeCompare(b.tag))
}

function Einzelheiten({ station, schritte, angaben, mitWallet, onZu }: { station: Station; mitWallet: boolean; schritte: Buchung[]; angaben: Herkunft['angaben']; onZu: () => void }) {
  return (
    <div className="flex items-start justify-between gap-4">
      <div className="grid gap-2">
        <p className="flex flex-wrap items-center gap-x-3 gap-y-1">
          <span className="font-semibold">{stationTitel(station)}</span>
          {artZweck(station.art, station.person) ? <span className="text-ink-muted">{artZweck(station.art, station.person)}</span> : null}
          <span className="tabular-nums">
            {menge(station.menge)} {station.symbol}
          </span>
          <TopfMarke topf={station.topf} />
          {station.einstand > 0 ? <span className="text-ink-muted tabular-nums">{euro(station.einstand)} eingesetzt</span> : null}
          {mitWallet ? <Link to="/wallet" search={{ wallet: station.wallet, symbol: station.symbol }}>Alles zu {station.walletname}</Link> : null}
        </p>
        <ul className="flex flex-wrap gap-x-8 gap-y-2">
          {schritte.map((s) =>
            s.vorgangId ? (
              <li key={s.vorgangId}>
                <Link to="/vorgaenge/$id" params={{ id: s.vorgangId }} className="inline-flex min-h-8 items-center tabular-nums">
                  {datum(s.tag)}: {menge(s.menge)} {s.symbol}
                </Link>
                <Angaben angabe={angaben[s.vorgangId]} />
              </li>
            ) : null,
          )}
        </ul>
      </div>
      <button type="button" aria-label="Auswahl aufheben" onClick={onZu} className="grid size-11 shrink-0 place-items-center rounded-control text-ink-muted hover:bg-sunken">
        <X aria-hidden="true" className="size-5" />
      </button>
    </div>
  )
}
