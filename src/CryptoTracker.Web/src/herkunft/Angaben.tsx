import { ExternalLink } from 'lucide-react'
import type { ReactNode } from 'react'
import type { Buchungsangabe, Empfaenger } from '../api/typen.ts'

export function Aussen({ adresse, children, className }: { adresse: string; children: ReactNode; className?: string }) {
  return (
    <a href={adresse} target="_blank" rel="noopener noreferrer" className={className ?? 'inline-flex min-h-8 items-center gap-1'}>
      {children}
      <ExternalLink aria-hidden="true" className="size-3.5 shrink-0" />
      <span className="sr-only">(öffnet einen neuen Tab)</span>
    </a>
  )
}

/** Die Adresse selbst ist der Link; ohne Explorer steht sie nur da. */
export function AnAdresse({ empfaenger: e }: { empfaenger: Empfaenger }) {
  return (
    <span className="flex flex-wrap items-center gap-x-1.5">
      <span className="text-ink-muted">Ging an</span>
      {e.link ? <Aussen adresse={e.link.adresse} className="inline-flex min-h-8 min-w-0 items-center gap-1"><span className="min-w-0 break-all">{e.adresse}</span></Aussen> : <span className="min-w-0 break-all">{e.adresse}</span>}
    </span>
  )
}

/** Was zu einer Buchung im Weg der Coins zum Nachsehen da ist. */
export function Angaben({ angabe }: { angabe: Buchungsangabe | undefined }) {
  if (!angabe) return null
  return (
    <span className="grid text-sm">
      {angabe.notiz ? <span className="wrap-anywhere text-ink-muted">„{angabe.notiz}“</span> : null}
      {angabe.links.map((l) => (
        <Aussen key={l.adresse} adresse={l.adresse} className="inline-flex min-h-8 w-fit items-center gap-1">Überweisung{l.seite ? ` (${l.seite})` : ''} auf {l.explorer}</Aussen>
      ))}
      {angabe.empfaenger ? <AnAdresse empfaenger={angabe.empfaenger} /> : null}
    </span>
  )
}
