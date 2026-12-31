import { useQuery } from '@tanstack/react-query'
import { getRouteApi, Link } from '@tanstack/react-router'
import { ArrowRight, ChevronRight } from 'lucide-react'
import { useState } from 'react'
import { walletAbfrage, walletsAbfrage } from '../api/abfragen.ts'
import type { Geldzeile, Vorgangsart, Walletansicht, Walletinhalt, Walletzeile } from '../api/typen.ts'
import { Auswahl, Fehler, Hinweis, Karte, Laedt, Umschalter } from '../ui/Bausteine.tsx'
import { anzahl, datum, euro, menge, zeitraum } from '../ui/format.ts'
import { Wegansicht, Zurueck } from './HerkunftSeiten.tsx'
import { buchungszeitraum, endetext, zeilentext } from './wallettexte.ts'

const route = getRouteApi('/wallet')

/** Ein Wallet als Ganzes: was hineinging, was herauskam, und der Weg dieser Coins vom Kauf bis heute. Geht auch für Wallets, die längst leer sind. */
export function WalletSeite() {
  const { wallet, symbol } = route.useSearch()
  const navigate = route.useNavigate()
  const alle = useQuery(walletsAbfrage)
  if (alle.isPending) return <Laedt />
  if (alle.isError) return <Fehler fehler={alle.error} />
  const w = alle.data.find((x) => x.wallet === wallet)
  const coin = symbol && w?.coins.includes(symbol) ? symbol : w?.coins[0]
  const zu = (ziel: string, neu?: string) => void navigate({ search: { wallet: ziel, symbol: neu }, replace: true, resetScroll: false })
  return (
    <div className="grid grid-cols-1 gap-6">
      <div>
        <Zurueck sonst="Bestand" />
        <h1 className="mt-1 break-words">{w ? <>{w.walletname} <span className="font-normal text-ink-muted">{w.person}</span></> : 'Hinein und heraus'}</h1>
        <p className="mt-1.5 text-ink-muted">Was hineinging, was herauskam und was aus diesen Coins geworden ist.</p>
      </div>
      <div className="grid gap-4 sm:flex sm:flex-wrap sm:items-end">
        <div className="min-w-0 sm:w-80">
          <Auswahl titel="Börse oder Wallet" wert={w?.wallet ?? ''} onWahl={(ziel) => zu(ziel, alle.data.find((x) => x.wallet === ziel)?.coins.find((c) => c === coin))}
            wahl={[...(w ? [] : [{ wert: '', text: 'Bitte wählen' }]), ...alle.data.map((x) => ({ wert: x.wallet, text: `${x.walletname} (${x.person})` }))]} />
        </div>
        {w && coin && w.coins.length > 1 ? <Coinwahl wallet={w} coin={coin} onWahl={(c) => zu(w.wallet, c)} /> : null}
      </div>
      {w && coin ? <Inhalt key={`${w.wallet}|${coin}`} wallet={w.wallet} symbol={coin} />
        : <Hinweis>{wallet ? 'In diesem Wallet lag noch nie etwas, oder es gibt es nicht.' : 'Wähle eine Börse oder ein Wallet.'}</Hinweis>}
    </div>
  )
}

function Coinwahl({ wallet, coin, onWahl }: { wallet: Walletinhalt; coin: string; onWahl: (coin: string) => void }) {
  return wallet.coins.length <= 3
    ? <Umschalter titel="Coin" wert={coin} onWahl={onWahl} wahl={wallet.coins.map((c) => ({ wert: c, text: c }))} />
    : <div className="sm:w-40"><Auswahl titel="Coin" wert={coin} onWahl={onWahl} wahl={wallet.coins.map((c) => ({ wert: c, text: c }))} /></div>
}

function Inhalt({ wallet, symbol }: { wallet: string; symbol: string }) {
  const abfrage = useQuery(walletAbfrage(wallet, symbol))
  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  const a = abfrage.data
  return (
    <>
      <p className="max-w-3xl text-lg">{a.saetze.join(' ')}</p>
      <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-2">
        <Seite titel="Hinein" zeilen={a.hinein} ansicht={a} hinein />
        <Seite titel="Heraus" zeilen={a.heraus} ansicht={a} />
      </div>
      <section className="grid grid-cols-1 gap-3">
        <div>
          <h2>Der ganze Weg dieser Coins</h2>
          <p className="text-ink-muted">Vom ersten Kauf bis heute, auch vor und nach {a.walletname}.</p>
        </div>
        <Wegansicht bild={a.bild} angaben={a.angaben} hier={{ wallet, symbol }} />
      </section>
      <section className="grid grid-cols-1 gap-3">
        <div>
          <h2>Gekauft und verkauft</h2>
          <p className="text-ink-muted">Nur die Coins, die einmal hier lagen. Kauf und Verkauf können woanders gewesen sein.</p>
        </div>
        <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-2">
          <Geld titel="Woher sie kamen" zeilen={a.anfaenge} summen={[['Kauf', 'Bezahlt']]} />
          <Geld titel="Was daraus wurde" zeilen={a.enden} summen={[['Verkauf', 'Verkauft um'], ['Zahlung', 'Eingekauft um']]} />
        </div>
      </section>
    </>
  )
}

function Seite({ titel, zeilen, ansicht: a, hinein }: { titel: string; zeilen: Walletzeile[]; ansicht: Walletansicht; hinein?: boolean }) {
  return (
    <Karte className="overflow-hidden">
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 border-b border-line px-4 py-3 sm:px-5">
        <h2>{titel}</h2>
        <p className="font-semibold tabular-nums">{menge(zeilen.reduce((s, z) => s + z.menge, 0))} {a.symbol}</p>
      </div>
      <ul>
        {zeilen.map((z) => (
          <li key={`${z.art}|${z.wallet}|${z.symbol}`} className="border-b border-line last:border-b-0">
            <details className="group">
              <summary className="flex min-h-11 items-center gap-2 px-4 py-3 hover:bg-sunken sm:px-5">
                <ChevronRight aria-hidden="true" className="size-4 shrink-0 text-ink-faint transition-transform group-open:rotate-90" />
                <span className="flex min-w-0 flex-1 flex-wrap items-baseline justify-between gap-x-4">
                  <span className="min-w-0">
                    <span className="block font-medium break-words">{zeilentext(z, hinein ?? false, a.person)}</span>
                    <span className="block text-sm text-ink-muted tabular-nums">{anzahl(z.buchungen.length, 'Buchung', 'Buchungen')}, {buchungszeitraum(z.buchungen)}</span>
                  </span>
                  <span className="ml-auto text-right tabular-nums">
                    <span className="block font-medium">{menge(z.menge)} {a.symbol}</span>
                    {z.euro !== null ? <span className="block text-sm text-ink-muted">{euro(z.euro)}</span> : null}
                  </span>
                </span>
              </summary>
              <Buchungen zeile={z} symbol={a.symbol} />
            </details>
          </li>
        ))}
        {!hinein && a.heute > 0 ? (
          <li className="px-4 py-3 sm:px-5">
            <Link to="/herkunft" search={{ wallet: a.wallet, symbol: a.symbol, topf: undefined }} className="flex flex-wrap items-baseline justify-between gap-x-4 no-underline hover:underline">
              <span className="inline-flex items-center gap-1.5 font-medium">Heute noch da<ArrowRight aria-hidden="true" className="size-4" /></span>
              <span className="font-medium tabular-nums">{menge(a.heute)} {a.symbol}</span>
            </Link>
          </li>
        ) : null}
        {zeilen.length === 0 && !(a.heute > 0) ? <li className="px-4 py-3 text-ink-muted sm:px-5">Nichts.</li> : null}
      </ul>
    </Karte>
  )
}

const zuerst = 20

function Buchungen({ zeile, symbol }: { zeile: Walletzeile; symbol: string }) {
  const [alle, setAlle] = useState(false)
  return (
    <div className="border-t border-line bg-sunken px-4 py-2 sm:px-5">
      <ul>
        {(alle ? zeile.buchungen : zeile.buchungen.slice(0, zuerst)).map((b) => (
          <li key={b.vorgangId}>
            <Link to="/vorgaenge/$id" params={{ id: b.vorgangId }} className="flex min-h-9 items-center justify-between gap-4 tabular-nums"><span>{datum(b.tag)}</span><span>{menge(b.menge)} {symbol}</span></Link>
          </li>
        ))}
      </ul>
      {zeile.buchungen.length > zuerst && !alle ? <button type="button" onClick={() => setAlle(true)} className="min-h-11 text-accent underline underline-offset-3">Alle {zeile.buchungen.length} Buchungen zeigen</button> : null}
      {zeile.wallet ? <Link to="/wallet" search={{ wallet: zeile.wallet, symbol }} className="inline-flex min-h-11 items-center gap-1.5">Alles zu {zeile.walletname}<ArrowRight aria-hidden="true" className="size-4" /></Link> : null}
    </div>
  )
}

const vieleZeilen = 8

function Geld({ titel, zeilen, summen }: { titel: string; zeilen: Geldzeile[]; summen: [Vorgangsart, string][] }) {
  const [alle, setAlle] = useState(false)
  const summe = summen.flatMap(([art, text]) => {
    const teile = zeilen.filter((z) => z.art === art)
    return teile.length > 0 ? [{ text, euro: teile.every((z) => z.euro !== null) ? teile.reduce((s, z) => s + (z.euro ?? 0), 0) : null }] : []
  })
  return (
    <Karte className="overflow-hidden">
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 border-b border-line px-4 py-3 sm:px-5">
        <h3 className="font-semibold">{titel}</h3>
        <p className="flex flex-wrap gap-x-4 tabular-nums">{summe.map((s) => <span key={s.text}>{s.text} <strong>{s.euro === null ? 'Kurs fehlt' : euro(s.euro)}</strong></span>)}</p>
      </div>
      <ul>
        {(alle ? zeilen : zeilen.slice(0, vieleZeilen)).map((z, i) => (
          <li key={i} className="flex flex-wrap items-baseline justify-between gap-x-4 border-b border-line px-4 py-3 last:border-b-0 sm:px-5">
            <span className="min-w-0">
              <span className="block font-medium">{endetext(z)}</span>
              <span className="block text-sm break-words text-ink-muted tabular-nums">{z.person}: {z.walletname}{z.art === null ? '' : `, ${zeitraum(z.von, z.bis)}`}</span>
            </span>
            <span className="ml-auto text-right tabular-nums">
              <span className="block font-medium">{menge(z.menge)} {z.symbol}</span>
              {z.euro !== null ? <span className="block text-sm text-ink-muted">{euro(z.euro)}{z.art === null ? ' eingesetzt' : ''}</span> : null}
            </span>
          </li>
        ))}
      </ul>
      {zeilen.length > vieleZeilen && !alle ? <button type="button" onClick={() => setAlle(true)} className="min-h-11 px-4 text-accent underline underline-offset-3 sm:px-5">Alle {zeilen.length} zeigen</button> : null}
    </Karte>
  )
}
