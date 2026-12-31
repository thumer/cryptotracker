import { useQuery } from '@tanstack/react-query'
import { getRouteApi, Link } from '@tanstack/react-router'
import { AlertTriangle, ChevronRight, Lock } from 'lucide-react'
import { jahreAbfrage } from '../api/abfragen.ts'
import type { Jahreszeile } from '../api/typen.ts'
import { Fehler, Karte, Laedt, Umschalter } from '../ui/Bausteine.tsx'
import { cx } from '../ui/cx.ts'
import { datum, euro } from '../ui/format.ts'
import { bedarfText, saldo } from './texte.ts'

const route = getRouteApi('/finanzamt')

/** Je Person alle Jahre mit ihrem Ergebnis. */
export function FinanzamtSeite() {
  const abfrage = useQuery(jahreAbfrage)
  const suche = route.useSearch()
  const navigate = route.useNavigate()
  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  const personen = [...new Set(abfrage.data.map((j) => j.person))].sort()
  const person = personen.find((p) => p === suche.person) ?? personen[0]
  if (!person) return <p>Es ist noch kein Vorgang erfasst.</p>

  return (
    <div className="grid max-w-4xl grid-cols-1 gap-6">
      <div>
        <h1>Finanzamt</h1>
        <p className="mt-1.5 text-ink-muted">Für jedes Jahr das Ergebnis und der Nachweis als Excel und PDF. Geschickt wird von hier nichts.</p>
      </div>
      {personen.length > 1 ? (
        <Umschalter titel="Person" wert={person} wahl={personen.map((p) => ({ wert: p, text: p }))} onWahl={(p) => void navigate({ search: { person: p }, replace: true })} />
      ) : null}
      <Karte className="overflow-hidden">
        <ul>
          {abfrage.data.filter((j) => j.person === person).map((j) => <Zeile key={j.jahr} jahr={j} />)}
        </ul>
      </Karte>
    </div>
  )
}

function Zeile({ jahr: j }: { jahr: Jahreszeile }) {
  const s = saldo(j.ergebnis)
  return (
    <li className="border-b border-line last:border-b-0">
      <Link to="/finanzamt/$person/$jahr" params={{ person: j.person, jahr: String(j.jahr) }}
        className="flex min-h-16 items-center gap-x-4 px-4 py-3 text-ink no-underline hover:bg-sunken hover:text-ink sm:px-5">
        <span className="w-12 text-lg font-semibold tabular-nums">{j.jahr}</span>
        <span className="grid min-w-0 flex-1 gap-0.5">
          {j.verjaehrt ? (
            <span className="font-medium">Verjährt</span>
          ) : (
            <span className={cx('font-medium', j.bedarf === 'Erklaeren' && 'text-accent', j.bedarf === 'Unklar' && 'text-warning')}>{bedarfText[j.bedarf]}</span>
          )}
          <span className="flex flex-wrap items-center gap-x-3 text-sm text-ink-muted">
            {j.verjaehrt ? <span>von dir vermerkt am {datum(j.verjaehrt)}</span> : null}
            {j.laeuft ? <span>läuft noch</span> : null}
            {j.festgeschrieben ? (
              <span className="inline-flex items-center gap-1"><Lock aria-hidden="true" className="size-3.5" />festgeschrieben am {datum(j.festgeschrieben)}</span>
            ) : null}
            {j.weichtAb ? <span className="inline-flex items-center gap-1 text-warning"><AlertTriangle aria-hidden="true" className="size-3.5" />Daten geändert</span> : null}
          </span>
        </span>
        <span className="grid justify-items-end text-right tabular-nums">
          {s !== 0 ? <span>{s < 0 ? 'Verlust' : 'Gewinn'} {euro(Math.abs(s))}</span> : null}
          {j.ergebnis.offeneSteuer > 0 ? <span className="text-sm text-ink-muted">Steuer {euro(j.ergebnis.offeneSteuer)}</span> : null}
        </span>
        <ChevronRight aria-hidden="true" className="size-5 shrink-0 text-ink-faint" />
      </Link>
    </li>
  )
}
