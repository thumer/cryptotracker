import { useQuery } from '@tanstack/react-query'
import { getRouteApi, Link } from '@tanstack/react-router'
import { ChevronRight, Download, MessagesSquare } from 'lucide-react'
import type { ReactNode } from 'react'
import { bestandAbfrage, staendeAbfrage, walletsAbfrage } from '../api/abfragen.ts'
import type { Coin, Personenbestand, Platz, Topfsumme, Walletstaende } from '../api/typen.ts'
import { Standmarke } from '../staende/StaendeSeite.tsx'
import { CoinName, Fehler, Karte, knopfAussehen, Laedt, TopfMarke, Umschalter } from '../ui/Bausteine.tsx'
import { coinFarbe } from '../ui/coins.ts'
import { cx } from '../ui/cx.ts'
import { anzahl, datumUhrzeit, euro, menge } from '../ui/format.ts'
import { kleinBis, nachWallet, type Walletbestand, type Walletplatz } from './gruppen.ts'

const route = getRouteApi('/')

export function BestandSeite() {
  const abfrage = useQuery(bestandAbfrage)
  const { person, nach } = route.useSearch()
  const navigate = route.useNavigate()

  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  const { personen, kursstand } = abfrage.data
  const gewaehlt = personen.find((p) => p.person === person) ?? personen[0]
  if (!gewaehlt)
    return (
      <div className="grid max-w-prose justify-items-start gap-4">
        <h1>Bestand</h1>
        <p>Es ist noch nichts da. Lies zuerst Dateien deiner Börsen und Wallets ein. Vorhandene Daten aus einem Paket lassen sich unter „Sicherung“ einspielen.</p>
        <Link to="/importieren" className={knopfAussehen('haupt')}><Download aria-hidden="true" className="size-4" />Einlesen</Link>
      </div>
    )

  return (
    <div className="grid gap-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div className="flex items-center gap-4"><h1>Bestand</h1><Link to="/importieren" className={`${knopfAussehen('neben', 'klein')} sm:hidden`}><Download aria-hidden="true" className="size-4" />Einlesen</Link>
          <Link to="/assistent" className={`${knopfAussehen('neben', 'klein')} -ml-1 sm:hidden`}><MessagesSquare aria-hidden="true" className="size-4" />Fragen</Link></div>
        {personen.length > 1 ? (
          <Umschalter
            titel="Person"
            wert={gewaehlt.person}
            wahl={personen.map((p) => ({ wert: p.person, text: p.person }))}
            onWahl={(wert) => void navigate({ search: { person: wert, nach }, replace: true })}
          />
        ) : null}
      </div>
      <Uebersicht bestand={gewaehlt} kursstand={kursstand} />
      <Umschalter
        titel="Gruppieren"
        wert={nach ?? 'coin'}
        wahl={[{ wert: 'coin', text: 'Nach Coin' }, { wert: 'wallet', text: 'Nach Börse/Wallet' }]}
        onWahl={(wert) => void navigate({ search: { person, nach: wert === 'wallet' ? wert : undefined }, replace: true, resetScroll: false })}
      />
      {nach === 'wallet' ? <Wallets wallets={nachWallet(gewaehlt.coins)} person={gewaehlt.person} /> : <Coins coins={gewaehlt.coins} />}
    </div>
  )
}

function Uebersicht({ bestand, kursstand }: { bestand: Personenbestand; kursstand: string | null }) {
  const anteil = bestand.wert > 0 ? (bestand.altbestand.wert / bestand.wert) * 100 : 0
  return (
    <Karte className="p-5 sm:p-7">
      <p className="text-ink-muted">Wert heute</p>
      <p className="text-4xl font-semibold tracking-tight tabular-nums sm:text-5xl">{kursstand ? euro(bestand.wert) : '–'}</p>
      <p className="mt-1 text-sm text-ink-muted">
        {kursstand ? `Kurse vom ${datumUhrzeit(kursstand)}, von Binance und CoinGecko` : 'Es sind gerade keine Kurse abrufbar. Mengen und Herkunft stimmen trotzdem.'}
      </p>
      {bestand.wert > 0 ? (
        <div aria-hidden="true" className="mt-6 flex h-3 gap-0.5 overflow-hidden rounded-full">
          <span className="bg-accent" style={{ width: `${anteil}%` }} />
          <span className="flex-1 bg-line-strong" />
        </div>
      ) : null}
      <div className="mt-5 grid gap-6 sm:grid-cols-2">
        <TopfUebersicht
          punkt="bg-accent" titel="Altbestand" untertitel="Gekauft bis 28.02.2021. Ein Verkauf ist steuerfrei. Er bleibt gesperrt." summe={bestand.altbestand} />
        <TopfUebersicht
          punkt="bg-line-strong" titel="Neubestand" untertitel="Gekauft ab 01.03.2021. Auf den Gewinn fallen 27,5 % Steuer an." summe={bestand.neubestand} mitSteuer />
      </div>
    </Karte>
  )
}

function TopfUebersicht({ punkt, titel, untertitel, summe, mitSteuer }: { punkt: string; titel: string; untertitel: string; summe: Topfsumme; mitSteuer?: boolean }) {
  return (
    <div>
      <h2 className="flex items-center gap-2 text-base">
        <span aria-hidden="true" className={`size-3 rounded-full ${punkt}`} />
        {titel}
      </h2>
      <p className="mt-1 text-2xl font-semibold tabular-nums">{euro(summe.wert)}</p>
      <dl className="mt-1 grid grid-cols-[auto_auto] justify-start gap-x-4 text-[0.9375rem]">
        <dt className="text-ink-muted">Eingesetzt</dt>
        <dd className="text-right tabular-nums">{euro(summe.einstand)}</dd>
        {mitSteuer ? (
          <>
            <dt className="text-ink-muted">Steuer, wenn heute alles verkauft wird</dt>
            <dd className="text-right tabular-nums">{summe.steuer === null ? 'offen' : euro(summe.steuer)}</dd>
          </>
        ) : null}
      </dl>
      <p className="mt-2 text-sm text-ink-muted">{untertitel}</p>
      {summe.ohneKurs.length > 0 ? <p className="mt-1 text-sm text-ink-muted">Ohne Kurs und nicht im Wert: {summe.ohneKurs.join(', ')}</p> : null}
    </div>
  )
}

function Coins({ coins }: { coins: Coin[] }) {
  const gross = coins.filter((c) => (c.wert ?? 0) >= kleinBis)
  const klein = coins.filter((c) => !gross.includes(c))
  return (
    <>
      <div className="grid gap-4">
        {gross.map((coin) => (
          <CoinKarte key={coin.symbol} coin={coin} />
        ))}
      </div>
      {klein.length > 0 ? (
        <Reste titel={`${anzahl(klein.length, 'kleiner Rest', 'kleine Reste')} unter ${kleinBis} € oder ohne Kurs`} offen={gross.length === 0}>
          <div className="mt-2 grid gap-4">
            {klein.map((coin) => (
              <CoinKarte key={coin.symbol} coin={coin} />
            ))}
          </div>
        </Reste>
      ) : null}
    </>
  )
}

function Reste({ titel, offen, className, children }: { titel: string; offen?: boolean; className?: string; children: ReactNode }) {
  return (
    <details className="group" open={offen}>
      <summary className={cx('flex min-h-11 w-fit items-center gap-1.5 rounded-control font-medium text-ink-muted hover:text-ink', className)}>
        <ChevronRight aria-hidden="true" className="size-4 transition-transform group-open:rotate-90" />
        {titel}
      </summary>
      {children}
    </details>
  )
}

function Wallets({ wallets, person }: { wallets: Walletbestand[]; person: string }) {
  const leere = useQuery(walletsAbfrage).data?.filter((w) => w.leer && w.person === person) ?? []
  const gross = wallets.filter((w) => w.plaetze.length > 0)
  const klein = wallets.filter((w) => w.plaetze.length === 0)
  const staende = useQuery(staendeAbfrage).data?.wallets
  const karte = (w: Walletbestand) => <WalletKarte key={w.wallet} wallet={w} pruefung={staende?.find((s) => s.wallet === w.wallet)} />
  return (
    <>
      <div className="grid gap-4">{gross.map(karte)}</div>
      {klein.length > 0 ? (
        <Reste titel={`${anzahl(klein.length, 'Wallet', 'Wallets')} nur mit kleinen Resten unter ${kleinBis} € oder ohne Kurs`} offen={gross.length === 0}>
          <div className="mt-2 grid gap-4">{klein.map(karte)}</div>
        </Reste>
      ) : null}
      {leere.length > 0 ? (
        <section className="grid gap-3">
          <h2>Heute leer</h2>
          <Karte className="overflow-hidden">
            <ul>
              {leere.map((w) => (
                <li key={w.wallet} className="border-b border-line last:border-b-0">
                  <Link to="/wallet" search={{ wallet: w.wallet }} className="flex items-center gap-3 px-4 py-3 text-ink no-underline hover:bg-sunken hover:text-ink sm:px-5">
                    <span className="flex min-w-0 flex-1 flex-wrap items-baseline justify-between gap-x-4 gap-y-0.5">
                      <span className="font-medium break-words">{w.walletname}</span><span className="text-sm text-ink-muted">Hinein und heraus: {anzahl(w.coins.length, 'Coin', 'Coins')}</span>
                    </span>
                    <ChevronRight aria-hidden="true" className="size-5 shrink-0 text-ink-faint" />
                  </Link>
                </li>
              ))}
            </ul>
          </Karte>
        </section>
      ) : null}
    </>
  )
}

function WalletKarte({ wallet: w, pruefung }: { wallet: Walletbestand; pruefung: Walletstaende | undefined }) {
  const zeilen = (plaetze: Walletplatz[]) => (
    <ul>
      {plaetze.map(({ symbol, platz }) => (
        <PlatzZeile key={`${symbol}|${platz.topf}`} symbol={symbol} platz={platz} anteil={w.wert ? (platz.wert ?? 0) / w.wert : 0} mitCoin />
      ))}
    </ul>
  )
  return (
    <Karte className="overflow-hidden">
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 border-b border-line px-4 py-3 sm:px-5">
        <h2 className="flex flex-wrap items-baseline gap-x-2.5">
          {w.walletname}
          <span className="text-base font-normal text-ink-muted">{anzahl(w.coins, 'Coin', 'Coins')}</span>
        </h2>
        <p className="text-xl font-semibold tabular-nums">{w.wert === null ? <span className="text-base font-normal text-ink-muted">kein Kurs</span> : euro(w.wert)}</p>
        {w.wert !== null && w.ohneKurs.length > 0 ? <p className="w-full text-sm text-ink-muted">Ohne Kurs und nicht im Wert: {w.ohneKurs.join(', ')}</p> : null}
        <div className="-mb-1.5 flex w-full flex-wrap gap-x-6">
          {pruefung ? (
            <Link to="/staende" search={{ wallet: w.wallet }} className="inline-flex min-h-9 items-center gap-1 no-underline hover:underline">
              <Standmarke stand={pruefung.staende[0]} /><ChevronRight aria-hidden="true" className="size-4 text-ink-faint" />
            </Link>
          ) : null}
          <Link to="/wallet" search={{ wallet: w.wallet }} className="inline-flex min-h-9 items-center gap-1 text-sm font-medium no-underline hover:underline">
            Hinein und heraus<ChevronRight aria-hidden="true" className="size-4 text-ink-faint" />
          </Link>
        </div>
      </div>
      {w.plaetze.length === 0 ? zeilen(w.reste) : zeilen(w.plaetze)}
      {w.plaetze.length > 0 && w.reste.length > 0 ? (
        <div className="border-t border-line">
          <Reste className="px-4 sm:px-5" titel={anzahl(new Set(w.reste.map((r) => r.symbol)).size, 'kleiner Rest', 'kleine Reste')}>
            <div className="border-t border-line">{zeilen(w.reste)}</div>
          </Reste>
        </div>
      ) : null}
    </Karte>
  )
}

function CoinKarte({ coin }: { coin: Coin }) {
  return (
    <Karte className="overflow-hidden">
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 border-b border-line px-4 py-3 sm:px-5">
        <h2 className="flex items-baseline gap-2.5">
          <CoinName symbol={coin.symbol} />
          <span className="text-base font-normal text-ink-muted tabular-nums">{menge(coin.menge)}</span>
        </h2>
        <p className="text-xl font-semibold tabular-nums">{coin.wert === null ? <span className="text-base font-normal text-ink-muted">kein Kurs</span> : euro(coin.wert)}</p>
      </div>
      <ul>
        {coin.plaetze.map((platz) => (
          <PlatzZeile key={`${platz.wallet}|${platz.topf}`} symbol={coin.symbol} platz={platz} anteil={platz.menge / coin.menge} />
        ))}
      </ul>
    </Karte>
  )
}

/** Ein Klick zeigt, woher genau diese Coins stammen. */
function PlatzZeile({ symbol, platz, anteil, mitCoin }: { symbol: string; platz: Platz; anteil: number; mitCoin?: boolean }) {
  return (
    <li className="border-b border-line last:border-b-0">
      <Link
        to="/herkunft"
        search={{ wallet: platz.wallet, symbol, topf: platz.topf }}
        aria-label={`${menge(platz.menge)} ${symbol}, ${platz.walletname}, ${platz.topf}: Herkunft zeigen`}
        className="grid grid-cols-[1fr_auto_auto] items-center gap-x-4 px-4 py-3 text-ink no-underline hover:bg-sunken hover:text-ink sm:grid-cols-[minmax(0,1.6fr)_minmax(0,1fr)_minmax(0,1fr)_minmax(0,1fr)_auto] sm:px-5"
      >
        <span className="grid min-w-0 gap-1">
          <span className="flex flex-wrap items-center gap-x-2.5 gap-y-1">
            {mitCoin ? <CoinName symbol={symbol} className="font-medium" /> : <span className="font-medium">{platz.walletname}</span>}
            <TopfMarke topf={platz.topf} />
          </span>
          <span aria-hidden="true" className="h-1.5 w-full max-w-60 overflow-hidden rounded-full bg-sunken">
            <span className="block h-full rounded-full" style={{ width: `${Math.max(1, anteil * 100)}%`, background: coinFarbe(symbol) }} />
          </span>
        </span>
        <span className="text-right max-sm:col-start-2">
          <span className="block font-medium tabular-nums">{platz.wert === null ? '–' : euro(platz.wert)}</span>
          <span className="block text-sm text-ink-muted tabular-nums">{menge(platz.menge)}</span>
        </span>
        <span className="text-right max-sm:hidden">
          <span className="block text-sm text-ink-muted">Eingesetzt</span>
          <span className="block tabular-nums">{euro(platz.einstand)}</span>
        </span>
        <span className="text-right max-sm:hidden">
          <span className="block text-sm text-ink-muted">Steuer bei Verkauf</span>
          <span className="block tabular-nums">{platz.topf === 'Altbestand' ? 'keine' : platz.steuer === null ? 'offen' : euro(platz.steuer)}</span>
        </span>
        <ChevronRight aria-hidden="true" className="size-5 text-ink-faint max-sm:col-start-3 max-sm:row-start-1" />
      </Link>
    </li>
  )
}
