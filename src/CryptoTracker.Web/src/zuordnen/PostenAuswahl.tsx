import { Check, ChevronRight, Lock, LockOpen, Sprout } from 'lucide-react'
import { Fragment, type ReactNode } from 'react'
import type { Postenwahl, Topf } from '../api/typen.ts'
import { CoinName, Karte, Knopf, Zahlenfeld } from '../ui/Bausteine.tsx'
import { coinFarbe } from '../ui/coins.ts'
import { cx } from '../ui/cx.ts'
import { anzahl, datum, euro, menge } from '../ui/format.ts'
import { ausgeschoepft, ausPosten, dieselbe, fuelle, jeBoerse, nurDiese, offen, summe, trenneReste, type Auswahl } from './auswahl.ts'

interface Gemeinsam {
  symbol: string
  gesucht: number
  auswahl: Auswahl
  onAuswahl: (auswahl: Auswahl) => void
  alle: readonly Postenwahl[]
}

/**
 * Wählt, aus welchen Posten die Coins kommen. Oben füllt sich ein Balken mit der gesuchten Menge, darunter steht jeder Posten
 * mit seiner Herkunft. Der Altbestand bleibt zu, bis die Person das Schloss selbst öffnet.
 */
export function PostenAuswahl({ gesperrt, onSperre, ...g }: Gemeinsam & {
  /** `null`, wenn hier kein Schloss nötig ist. */
  gesperrt: boolean | null
  onSperre: (gesperrt: boolean) => void
}) {
  const toepfe = (['Neubestand', 'Altbestand'] as const).map((topf) => ({ topf, posten: g.alle.filter((p) => p.topf === topf) })).filter((t) => t.posten.length > 0)
  const standard = ausPosten(g.alle, 'standard')
  return (
    <div className="grid grid-cols-1 gap-4">
      <Verteilung {...g} />
      {!dieselbe(g.auswahl, standard) ? (
        <Knopf art="leise" groesse="klein" className="w-fit" onClick={() => g.onAuswahl(standard)}>Automatische Auswahl wiederherstellen</Knopf>
      ) : null}
      {toepfe.map(({ topf, posten }) => {
        const zu = topf === 'Altbestand' && gesperrt === true
        return (
          <Karte key={topf} className="overflow-hidden">
            <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2 border-b border-line px-4 py-3 sm:px-5">
              <div>
                <h3 className="flex items-center gap-2">
                  {topf === 'Altbestand' ? <Lock aria-hidden="true" className="size-4 text-accent" /> : <Sprout aria-hidden="true" className="size-4 text-ink-muted" />}
                  {topf}
                </h3>
                <p className="text-sm text-ink-muted tabular-nums">
                  {menge(posten.reduce((s, p) => s + p.menge, 0))} {g.symbol} da
                </p>
              </div>
              {topf === 'Altbestand' && gesperrt !== null ? (
                <Knopf groesse="klein" aria-pressed={!zu} onClick={() => onSperre(!gesperrt)}>
                  {zu ? <LockOpen aria-hidden="true" className="size-4" /> : <Lock aria-hidden="true" className="size-4" />}
                  {zu ? 'Freigeben' : 'Wieder sperren'}
                </Knopf>
              ) : null}
            </div>
            {zu && !posten.some((p) => (g.auswahl[p.id] ?? 0) > 0) ? (
              <p className="px-4 py-3 text-[0.9375rem] text-ink-muted sm:px-5">
                Gesperrt. Diese Coins kannst du steuerfrei verkaufen; einmal weg, kommt dieser Vorteil nicht wieder.
              </p>
            ) : (
              <>
                {posten.length > 1 && !zu ? <Boersen {...g} posten={posten} topf={topf} /> : null}
                <Liste {...g} posten={posten} zu={zu} />
              </>
            )}
          </Karte>
        )
      })}
    </div>
  )
}

/** Ein Griff für alle Käufe einer Börse. Je Topf getrennt, damit nie nebenbei Altbestand mitgeht. */
function Boersen({ posten, topf, symbol, gesucht, auswahl, onAuswahl, alle }: Gemeinsam & { posten: readonly Postenwahl[]; topf: Topf }) {
  return (
    <div role="group" aria-label={`Alles von einer Börse, ${topf}`} className="flex flex-wrap items-center gap-2 border-b border-line px-4 py-3 sm:px-5">
      <span className="mr-1 text-sm text-ink-muted">Alles von</span>
      {jeBoerse(posten).map((b) => {
        const ganz = ausgeschoepft(auswahl, b.posten, gesucht)
        return (
          <Knopf
            key={b.name} groesse="klein" aria-pressed={ganz} className={cx('tabular-nums', ganz && 'border-accent! bg-accent-soft! text-accent!')}
            onClick={() => onAuswahl(ganz ? { ...auswahl, ...Object.fromEntries(b.posten.map((p) => [p.id, 0])) } : nurDiese(auswahl, b.posten, alle, gesucht))}
          >
            {ganz ? <Check aria-hidden="true" className="size-4" /> : null}
            {b.name}
            <span className="font-normal text-ink-muted">{menge(b.menge)} {symbol}</span>
          </Knopf>
        )
      })}
    </div>
  )
}

function Verteilung({ symbol, gesucht, auswahl, alle }: Gemeinsam) {
  const rest = offen(auswahl, gesucht)
  const breite = Math.max(gesucht, summe(auswahl))
  const teile = alle.filter((p) => (auswahl[p.id] ?? 0) > 0)
  const farbe: Record<Topf, string> = { Altbestand: 'bg-accent', Neubestand: 'bg-line-strong' }
  return (
    <div>
      <div className="flex flex-wrap items-baseline justify-between gap-x-4">
        <p className="font-medium tabular-nums">
          {menge(summe(auswahl))} von {menge(gesucht)} {symbol} verteilt
        </p>
        <p role="status" className={cx('text-[0.9375rem] tabular-nums', rest === 0 ? 'text-accent' : 'font-medium text-warning')}>
          {rest === 0 ? 'Vollständig' : rest > 0 ? `Noch ${menge(rest)} ${symbol} zu verteilen` : `${menge(-rest)} ${symbol} zu viel`}
        </p>
      </div>
      <div aria-hidden="true" className="mt-2 flex h-4 gap-0.5 overflow-hidden rounded-full bg-sunken ring-1 ring-line ring-inset">
        {teile.map((p) => (
          <span key={p.id} className={cx('h-full min-w-0.5 transition-[width]', farbe[p.topf])} style={{ width: `${((auswahl[p.id] ?? 0) / breite) * 100}%` }} />
        ))}
      </div>
      <p className="mt-1.5 flex flex-wrap gap-x-4 text-sm text-ink-muted">
        {(['Neubestand', 'Altbestand'] as const).filter((t) => teile.some((p) => p.topf === t)).map((t) => (
          <span key={t} className="inline-flex items-center gap-1.5">
            <span aria-hidden="true" className={cx('size-2.5 rounded-full', farbe[t])} />
            {t}
          </span>
        ))}
      </p>
    </div>
  )
}

function Liste({ posten, zu, ...g }: Gemeinsam & { posten: readonly Postenwahl[]; zu: boolean }) {
  const { sichtbar, reste } = trenneReste(posten, g.auswahl, g.gesucht)
  const zeilen = (liste: readonly Postenwahl[]): ReactNode => (
    <ul>
      {liste.map((p) => (
        <Zeile key={p.id} posten={p} zu={zu} {...g} />
      ))}
    </ul>
  )
  return (
    <>
      {zeilen(sichtbar)}
      {reste.length > 0 ? (
        <details className="group border-t border-line">
          <summary className="flex min-h-11 items-center gap-1.5 px-4 text-ink-muted hover:text-ink sm:px-5">
            <ChevronRight aria-hidden="true" className="size-4 transition-transform group-open:rotate-90" />
            {anzahl(reste.length, 'sehr kleiner Rest', 'sehr kleine Reste')}, zusammen {menge(reste.reduce((s, p) => s + p.menge, 0))} {g.symbol}
          </summary>
          {zeilen(reste)}
        </details>
      ) : null}
    </>
  )
}

const beginn = { Kauf: 'Gekauft', Zugang: 'Kostenlos erhalten', Unbelegt: 'Zugang ohne Beleg' } as const

function Zeile({ posten: p, zu, symbol, gesucht, auswahl, onAuswahl, alle }: Gemeinsam & { posten: Postenwahl; zu: boolean }) {
  const gewaehlt = auswahl[p.id] ?? 0
  const name = `${beginn[p.herkunft.art]} ${datum(p.herkunft.tag)}, ${p.herkunft.walletname}`
  const ganz = gewaehlt > 0 && (gewaehlt >= p.menge || gewaehlt >= gesucht)
  // Ist schon alles verteilt, tauscht der Knopf: Dieser Posten kommt hinein, andere werden dafür kürzer.
  const nimm = () => onAuswahl(ganz ? { ...auswahl, [p.id]: 0 } : offen(auswahl, gesucht) > 0 ? fuelle(auswahl, p, gesucht) : nurDiese(auswahl, [p], alle, gesucht))
  return (
    <li className={cx('grid gap-x-4 gap-y-2 border-b border-line px-4 py-3 last:border-b-0 sm:grid-cols-[minmax(0,1fr)_19rem] sm:items-center sm:px-5', gewaehlt > 0 && 'bg-accent-soft/45')}>
      <div className="min-w-0">
        <p className="flex flex-wrap items-center gap-x-1.5 gap-y-0.5 font-medium">
          {p.herkunft.symbole.map((s, i) => (
            <Fragment key={i}>
              {i > 0 ? <ChevronRight aria-label="dann" className="size-3.5 text-ink-faint" /> : null}
              <CoinName symbol={s} />
            </Fragment>
          ))}
        </p>
        <p className="text-sm text-ink-muted">{name}</p>
        <p className="text-sm text-ink-muted tabular-nums">
          {euro(p.einstand)} eingesetzt
          {p.angeschafft !== p.herkunft.tag ? `, steuerlich vom ${datum(p.angeschafft)}` : null}
        </p>
        <span aria-hidden="true" className="mt-1.5 block h-1.5 overflow-hidden rounded-full bg-sunken ring-1 ring-line ring-inset">
          <span className="block h-full rounded-full transition-[width]" style={{ width: `${(Math.min(gewaehlt, p.menge) / p.menge) * 100}%`, background: coinFarbe(symbol) }} />
        </span>
      </div>
      <div className="grid grid-cols-[minmax(0,1fr)_5.5rem] items-start gap-2">
        <div>
          <Zahlenfeld
            aria-label={`Menge aus: ${name}`} wert={gewaehlt === 0 ? null : gewaehlt} placeholder="0" einheit={symbol} disabled={zu}
            aria-invalid={gewaehlt > p.menge * (1 + 1e-12) || undefined}
            onWert={(wert) => onAuswahl({ ...auswahl, [p.id]: wert ?? 0 })}
          />
          <p className={cx('mt-0.5 text-right text-sm tabular-nums', gewaehlt > p.menge * (1 + 1e-12) ? 'text-danger' : 'text-ink-muted')}>
            {gewaehlt > p.menge * (1 + 1e-12) ? 'nur ' : 'von '}{menge(p.menge)}
          </p>
        </div>
        <Knopf disabled={zu} onClick={nimm} aria-label={`${ganz ? 'Nichts' : 'Nehmen'}: ${name}`} className="px-2">{ganz ? 'Nichts' : 'Nehmen'}</Knopf>
      </div>
    </li>
  )
}
