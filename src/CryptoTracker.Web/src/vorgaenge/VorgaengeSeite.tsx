import { useQuery } from '@tanstack/react-query'
import { getRouteApi, Link } from '@tanstack/react-router'
import { ArrowRight, ChevronRight, Download, Link2, ListChecks } from 'lucide-react'
import { useMemo } from 'react'
import { vorgaengeAbfrage } from '../api/abfragen.ts'
import type { Vorgangszeile } from '../api/typen.ts'
import { Auswahl, CoinName, eingabefeld, Fehler, Karte, knopfAussehen, Laedt, TopfMarke, Umschalter } from '../ui/Bausteine.tsx'
import { anzahl, datum, euro, menge } from '../ui/format.ts'
import { filterarten, filtertext, passt } from './filter.ts'
import { artText, zweckText } from './texte.ts'

const route = getRouteApi('/vorgaenge')

export function VorgaengeSeite() {
  const abfrage = useQuery(vorgaengeAbfrage)
  const suche = route.useSearch()
  const navigate = route.useNavigate()
  const art = suche.art ?? 'wichtig'
  const zeilen = useMemo(() => (abfrage.data ?? []).filter((z) => passt(z, { ...suche, art })), [abfrage.data, suche, art])

  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />

  const setze = (neu: Partial<typeof suche>) => void navigate({ search: (alt) => ({ ...alt, ...neu }), replace: true })
  const alle = abfrage.data
  const personen = [...new Set(alle.map((z) => z.person))].sort()
  const coins = [...new Set(alle.flatMap((z) => [z.vonSymbol, z.nachSymbol]).filter((s) => s !== null))].sort()
  const jahre = [...new Set(alle.map((z) => z.tag.slice(0, 4)))]
  const jeJahr = jahre.map((jahr) => ({ jahr, zeilen: zeilen.filter((z) => z.tag.startsWith(jahr)) })).filter((g) => g.zeilen.length > 0)

  return (
    <div className="grid gap-6">
      <div className="flex flex-wrap items-center justify-between gap-4"><h1>Vorgänge</h1><Link to="/importieren" className={`${knopfAussehen('neben', 'klein')} sm:hidden`}><Download aria-hidden="true" className="size-4" />Einlesen</Link></div>
      <div className="grid gap-4">
        <Umschalter titel="Art" wert={art} wahl={filterarten.map((a) => ({ wert: a, text: filtertext[a] }))} onWahl={(wert) => setze({ art: wert })} />
        <div className="grid grid-cols-3 gap-2 sm:flex sm:gap-3">
          <Auswahl titel="Person" wert={suche.person ?? ''} onWahl={(w) => setze({ person: w || undefined })}
            wahl={[{ wert: '', text: 'Alle' }, ...personen.map((p) => ({ wert: p, text: p }))]} />
          <Auswahl titel="Coin" wert={suche.coin ?? ''} onWahl={(w) => setze({ coin: w || undefined })}
            wahl={[{ wert: '', text: 'Alle' }, ...coins.map((c) => ({ wert: c, text: c }))]} />
          <Auswahl titel="Jahr" wert={suche.jahr ?? ''} onWahl={(w) => setze({ jahr: w || undefined })}
            wahl={[{ wert: '', text: 'Alle' }, ...jahre.map((j) => ({ wert: j, text: j }))]} />
        </div>
        <label className="grid gap-1 text-sm text-ink-muted sm:max-w-md">
          Suchen in Kommentar, Wallet und Coin
          <input type="search" value={suche.suche ?? ''} onChange={(e) => setze({ suche: e.target.value || undefined })} className={eingabefeld} autoComplete="off" />
        </label>
        <label className="flex min-h-11 w-fit cursor-pointer items-center gap-2.5">
          <input type="checkbox" className="size-5 shrink-0 accent-accent" checked={suche.waehlbar ?? false} onChange={(e) => setze({ waehlbar: e.target.checked || undefined })} />
          Nur Vorgänge, bei denen ich die Coins wählen kann
        </label>
        <label className="-mt-3 flex min-h-11 w-fit cursor-pointer items-center gap-2.5">
          <input type="checkbox" className="size-5 shrink-0 accent-accent" checked={suche.blockchain ?? false} onChange={(e) => setze({ blockchain: e.target.checked || undefined })} />
          Nur Vorgänge mit Link zur Blockchain
        </label>
      </div>
      <p role="status" className="text-sm text-ink-muted">{anzahl(zeilen.length, 'Vorgang', 'Vorgänge')}</p>
      {jeJahr.length === 0 ? <p>Dazu gibt es keinen Vorgang. Mit „Alles“ erscheinen auch Gebühren und kostenlose Zugänge.</p> : null}
      {jeJahr.map((gruppe) => (
        <section key={gruppe.jahr} aria-labelledby={`jahr-${gruppe.jahr}`}>
          <h2 id={`jahr-${gruppe.jahr}`} className="mb-2">{gruppe.jahr}</h2>
          <Karte className="overflow-hidden">
            <ul>
              {gruppe.zeilen.map((zeile) => (
                <Zeile key={zeile.id} zeile={zeile} />
              ))}
            </ul>
          </Karte>
        </section>
      ))}
    </div>
  )
}

function Zeile({ zeile }: { zeile: Vorgangszeile }) {
  return (
    <li className="border-b border-line last:border-b-0">
      <Link
        to="/vorgaenge/$id"
        params={{ id: zeile.id }}
        className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 gap-y-1 px-4 py-3 text-ink no-underline hover:bg-sunken hover:text-ink sm:px-5 md:grid-cols-[10rem_minmax(0,1.6fr)_minmax(0,1.2fr)_8.5rem_auto]"
      >
        <span className="max-md:order-2 max-md:col-span-2 max-md:flex max-md:gap-2 max-md:text-sm">
          <span className="block text-ink-muted tabular-nums md:text-sm">{datum(zeile.tag)}</span>
          <span className="block font-medium">{artText[zeile.art]}</span>
          {zweckText[zeile.art] ? <span className="block text-ink-muted md:text-sm">{zweckText[zeile.art]}</span> : null}
        </span>
        <span className="flex min-w-0 flex-wrap items-center gap-x-2 gap-y-0.5 tabular-nums max-md:order-1">
          <MengenText zeile={zeile} />
        </span>
        <span className="min-w-0 text-[0.9375rem] text-ink-muted max-md:order-4 max-md:col-span-2 max-md:text-sm">
          {zeile.person}: {zeile.walletname}
          {zeile.nachWalletname ? ` → ${zeile.nachPerson === zeile.person ? '' : `${zeile.nachPerson}: `}${zeile.nachWalletname}` : null}
          {zeile.links.length > 0 ? (
            <span title="Mit Link zur Blockchain">
              <Link2 aria-hidden="true" className="ml-1.5 inline size-4 text-ink-faint" />
              <span className="sr-only">, mit Link zur Blockchain</span>
            </span>
          ) : null}
          {zeile.notiz ? <span className="block truncate text-sm" title={zeile.notiz}>„{zeile.notiz}“</span> : null}
          {zeile.waehlbar ? (
            <span className="flex items-center gap-1.5 text-sm text-accent">
              <ListChecks aria-hidden="true" className="size-4 shrink-0" />
              {zeile.festgelegt ? 'Coins von dir gewählt' : 'Coins wählbar'}
            </span>
          ) : null}
        </span>
        <span className="text-right max-md:order-1">
          <span className="block font-medium tabular-nums">{zeile.wertEur === null ? '' : euro(zeile.wertEur)}</span>
          <span className="max-md:hidden">
            <TopfMarke topf={zeile.topf} />
          </span>
        </span>
        <ChevronRight aria-hidden="true" className="size-5 text-ink-faint max-md:hidden" />
      </Link>
    </li>
  )
}

/** „0,2 BTC → 5 ETH“; bei einem Transfer zählt nur, was ankommt. */
export function MengenText({ zeile }: { zeile: Vorgangszeile }) {
  const von = zeile.vonSymbol !== null && zeile.vonSymbol !== zeile.nachSymbol
  return (
    <>
      {von && zeile.vonMenge !== null ? (
        <span className="inline-flex items-center gap-1.5">
          {menge(zeile.vonMenge)} <CoinName symbol={zeile.vonSymbol!} />
        </span>
      ) : null}
      {von && zeile.nachSymbol ? <ArrowRight aria-label="wird zu" className="size-4 shrink-0 text-ink-faint" /> : null}
      {zeile.nachSymbol && zeile.nachMenge !== null ? (
        <span className="inline-flex items-center gap-1.5">
          {menge(zeile.nachMenge)} <CoinName symbol={zeile.nachSymbol} />
        </span>
      ) : null}
    </>
  )
}
