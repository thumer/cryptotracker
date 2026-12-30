import { AlertTriangle, Lock, Sprout } from 'lucide-react'
import { useState, type ComponentProps, type ReactNode } from 'react'
import type { Topf } from '../api/typen.ts'
import { coinFarbe } from './coins.ts'
import { cx } from './cx.ts'
import { menge } from './format.ts'
import { zahlAus } from './zahl.ts'

export function Karte({ children, className }: { children: ReactNode; className?: string }) {
  return <section className={cx('rounded-card border border-line bg-surface', className)}>{children}</section>
}

/** Farbpunkt und Name; die Farbe steht nie allein. */
export function CoinName({ symbol, className }: { symbol: string; className?: string }) {
  return (
    <span className={cx('inline-flex items-center gap-1.5 whitespace-nowrap', className)}>
      <span aria-hidden="true" className="size-2.5 shrink-0 rounded-full" style={{ background: coinFarbe(symbol) }} />
      {symbol}
    </span>
  )
}

export function TopfMarke({ topf }: { topf: Topf | null }) {
  if (topf === null) return <span className="text-sm text-ink-muted">Alt und Neu</span>
  const alt = topf === 'Altbestand'
  const Zeichen = alt ? Lock : Sprout
  return (
    <span className={cx('inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-[0.8125rem] font-medium whitespace-nowrap', alt ? 'bg-accent-soft text-accent' : 'bg-sunken text-ink-muted')}>
      <Zeichen aria-hidden="true" className="size-3.5" />
      {topf}
    </span>
  )
}

export interface Wahl<T extends string> {
  wert: T
  text: string
  anzahl?: number
}

/** Eine Auswahl unter wenigen Möglichkeiten in einer Zeile; was nicht passt, lässt sich seitlich schieben. */
export function Umschalter<T extends string>({ titel, wert, wahl, onWahl }: { titel: string; wert: T; wahl: readonly Wahl<T>[]; onWahl: (wert: T) => void }) {
  return (
    <fieldset className="min-w-0">
      <legend className="sr-only">{titel}</legend>
      <div className="flex max-w-full gap-1 overflow-x-auto rounded-control bg-sunken p-1 [scrollbar-width:none] sm:w-fit">
        {wahl.map((w) => (
          <label
            key={w.wert}
            className={cx(
              'relative flex min-h-9 flex-1 shrink-0 cursor-pointer items-center justify-center gap-1.5 rounded-[0.4375rem] px-3 font-medium whitespace-nowrap transition-colors sm:px-3.5',
              'has-[:focus-visible]:outline-2 has-[:focus-visible]:outline-focus',
              w.wert === wert ? 'bg-surface text-ink shadow-sm ring-1 ring-line-strong' : 'text-ink-muted hover:text-ink',
            )}
          >
            <input type="radio" name={titel} className="sr-only" checked={w.wert === wert} onChange={() => onWahl(w.wert)} />
            {w.text}
            {w.anzahl !== undefined ? <span className="text-sm text-ink-muted tabular-nums">{w.anzahl}</span> : null}
          </label>
        ))}
      </div>
    </fieldset>
  )
}

export function Auswahl({ titel, wert, wahl, onWahl }: { titel: string; wert: string; wahl: readonly { wert: string; text: string }[]; onWahl: (wert: string) => void }) {
  return (
    <label className="grid min-w-0 gap-1 text-sm text-ink-muted">
      {titel}
      <select value={wert} onChange={(e) => onWahl(e.target.value)} className="min-h-11 min-w-0 rounded-control border border-line-strong bg-surface px-2.5 text-base text-ink">
        {wahl.map((w) => (
          <option key={w.wert} value={w.wert}>
            {w.text}
          </option>
        ))}
      </select>
    </label>
  )
}

/** Eine Kennzahl mit ihrer Beschriftung darüber. */
export function Zahl({ titel, wert, zusatz, gross }: { titel: string; wert: ReactNode; zusatz?: ReactNode; gross?: boolean }) {
  return (
    <div className="min-w-0">
      <dt className="text-sm text-ink-muted">{titel}</dt>
      <dd className={cx('font-semibold tabular-nums', gross ? 'text-2xl' : 'text-lg')}>{wert}</dd>
      {zusatz ? <dd className="text-sm text-ink-muted">{zusatz}</dd> : null}
    </div>
  )
}

export const Laedt = () => (
  <p role="status" className="py-16 text-center text-ink-muted">
    Wird geladen …
  </p>
)

export function Fehler({ fehler }: { fehler: Error }) {
  return (
    <p role="alert" className="flex items-start gap-2.5 rounded-card bg-danger-soft p-4 text-danger">
      <AlertTriangle aria-hidden="true" className="mt-0.5 size-5 shrink-0" />
      {fehler.message}
    </p>
  )
}

const knopfarten = {
  // Die eine Handlung, um die es auf der Seite geht.
  haupt: 'bg-accent text-accent-ink font-semibold enabled:hover:bg-accent-hover',
  neben: 'border border-line-strong bg-surface text-ink font-medium enabled:hover:bg-sunken',
  leise: 'text-accent font-medium enabled:hover:bg-sunken',
} as const

const knopfgroessen = { normal: 'min-h-11 px-4', klein: 'min-h-9 px-2.5 text-sm' } as const

export const knopfAussehen = (art: keyof typeof knopfarten = 'neben', groesse: keyof typeof knopfgroessen = 'normal') =>
  cx('inline-flex items-center justify-center gap-2 rounded-control whitespace-nowrap no-underline transition-colors disabled:cursor-not-allowed disabled:opacity-55', knopfarten[art], knopfgroessen[groesse])

export function Knopf({ art, groesse, className, type = 'button', ...rest }: ComponentProps<'button'> & { art?: keyof typeof knopfarten; groesse?: keyof typeof knopfgroessen }) {
  return <button type={type} className={cx(knopfAussehen(art, groesse), className)} {...rest} />
}

export const eingabefeld =
  'min-h-11 w-full min-w-0 rounded-control border border-line-strong bg-surface px-3 text-base text-ink tabular-nums aria-[invalid=true]:border-danger'

/** Eine Zahl in österreichischer Schreibweise. Was sich nicht lesen lässt, bleibt stehen und wird rot. */
export function Zahlenfeld({ wert, onWert, einheit, format = menge, className, ...rest }: Omit<ComponentProps<'input'>, 'value' | 'onChange'> & {
  wert: number | null
  onWert: (wert: number | null) => void
  einheit?: string
  format?: (wert: number) => string
}) {
  // Nur solange getippt wird, zählt der Text; danach steht immer da, womit gerechnet wird.
  const [text, setText] = useState<string | null>(null)
  const ungueltig = text !== null && text.trim() !== '' && zahlAus(text) === null
  return (
    <span className={cx('relative block', className)}>
      <input
        type="text" inputMode="decimal" autoComplete="off" aria-invalid={ungueltig || undefined}
        value={text ?? (wert === null ? '' : format(wert))}
        onChange={(e) => { setText(e.target.value); onWert(zahlAus(e.target.value)) }}
        onBlur={() => { if (!ungueltig) setText(null) }}
        className={cx(eingabefeld, 'text-right', einheit && 'pr-13')} {...rest}
      />
      {einheit ? <span aria-hidden="true" className="pointer-events-none absolute inset-y-0 right-3 grid place-items-center text-sm text-ink-muted">{einheit}</span> : null}
    </span>
  )
}

export function Hinweis({ children, art = 'ruhig' }: { children: ReactNode; art?: 'ruhig' | 'warnung' }) {
  return <div className={cx('rounded-card px-4 py-3 text-[0.9375rem]', art === 'warnung' ? 'bg-warning-soft text-warning' : 'bg-sunken text-ink-muted')}>{children}</div>
}
