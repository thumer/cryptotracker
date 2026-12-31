import { Link } from '@tanstack/react-router'
import { useState } from 'react'
import type { Flussbild, Herkunft } from '../api/typen.ts'
import { TopfMarke } from '../ui/Bausteine.tsx'
import { coinFarbe } from '../ui/coins.ts'
import { datum, euro, menge } from '../ui/format.ts'
import { Angaben } from './Angaben.tsx'
import { artTitel, artZweck } from './texte.ts'

const zuerst = 6

/** Derselbe Weg zum Lesen: je Faden eine Karte mit jedem einzelnen Schritt. */
export function Schritte({ bild, angaben, hier }: { bild: Flussbild; angaben: Herkunft['angaben']; hier: string | undefined }) {
  const [alle, setAlle] = useState(false)
  const faeden = [...bild.faeden].sort((a, b) => b.einstand - a.einstand)
  const sichtbar = alle ? faeden : faeden.slice(0, zuerst)
  return (
    <div className="grid gap-4 p-4 sm:p-5">
      <ol className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
        {sichtbar.map((faden, i) => (
          <li key={i} className="rounded-card border border-line p-4">
            <p className="mb-3 flex flex-wrap items-center justify-between gap-2">
              <span className="font-semibold tabular-nums">{faden.einstand > 0 ? `${euro(faden.einstand)} eingesetzt` : 'Ohne Kosten'}</span>
              <TopfMarke topf={faden.topf} />
            </p>
            <ol>
              {faden.schritte.map((s, n) => (
                <li key={n} className="relative grid grid-cols-[1rem_1fr] gap-x-3 pb-4 last:pb-0">
                  {n < faden.schritte.length - 1 ? (
                    <span aria-hidden="true" className="absolute top-3 bottom-[-0.25rem] left-[0.4375rem] w-0.5" style={{ background: coinFarbe(s.symbol) }} />
                  ) : null}
                  <span aria-hidden="true" className="relative mt-1.5 size-4 rounded-full border-[3px] border-surface" style={{ background: coinFarbe(s.symbol) }} />
                  <span className="min-w-0">
                    <span className="flex flex-wrap justify-between gap-x-3">
                      <span><span className="font-medium">{artTitel(s.art)}</span>{artZweck(s.art, s.person) ? <span className="text-sm text-ink-muted"> · {artZweck(s.art, s.person)}</span> : null}</span>
                      <span className="text-sm text-ink-muted tabular-nums">{datum(s.tag)}</span>
                    </span>
                    <span className="block text-[0.9375rem] tabular-nums">
                      {menge(s.menge)} {s.symbol}
                    </span>
                    <span className="block text-sm text-ink-muted">
                      {s.walletname}
                      {s.vorgangId ? (
                        <>
                          {' · '}
                          {s.vorgangId === hier ? <strong className="text-ink">Dieser Vorgang</strong> : <Link to="/vorgaenge/$id" params={{ id: s.vorgangId }}>Buchung</Link>}
                        </>
                      ) : null}
                    </span>
                    {s.vorgangId ? <Angaben angabe={angaben[s.vorgangId]} /> : null}
                  </span>
                </li>
              ))}
            </ol>
          </li>
        ))}
      </ol>
      {faeden.length > zuerst ? (
        <button type="button" onClick={() => setAlle(!alle)} className="min-h-11 w-fit rounded-control border border-line-strong px-4 font-medium hover:bg-sunken">
          {alle ? 'Weniger zeigen' : `Alle ${faeden.length} Wege zeigen`}
        </button>
      ) : null}
    </div>
  )
}
