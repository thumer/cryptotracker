import { ExternalLink } from 'lucide-react'
import type { Vorgangszeile } from '../api/typen.ts'
import { Hinweis, knopfAussehen } from '../ui/Bausteine.tsx'
import { datumUhrzeit, menge, uhrzeitUtc } from '../ui/format.ts'

/** Der Weg zur echten Überweisung und die eigenen Angaben zum Danebenhalten. */
export function Blockchain({ vorgang }: { vorgang: Vorgangszeile }) {
  const { links, nurIntern, vonSymbol, vonMenge, nachSymbol, nachMenge } = vorgang
  if (links.length === 0)
    return nurIntern ? (
      <p className="max-w-3xl text-sm text-ink-muted">
        Kein Link zur Blockchain: Gespeichert ist hier nur eine Angabe, die wahrscheinlich von der Börse selbst stammt, keine Nummer aus der Blockchain.
      </p>
    ) : null

  const mengen = [
    vonSymbol && vonMenge !== null ? `${menge(vonMenge)} ${vonSymbol} abgegangen` : null,
    nachSymbol && nachMenge !== null ? `${menge(nachMenge)} ${nachSymbol} angekommen` : null,
  ].filter((m) => m !== null)
  return (
    <section aria-labelledby="blockchain" className="grid max-w-3xl gap-3">
      <h2 id="blockchain">In der Blockchain nachsehen</h2>
      <div className="flex flex-wrap gap-2">
        {links.map((link) => (
          <a key={link.adresse} href={link.adresse} target="_blank" rel="noopener noreferrer" className={knopfAussehen()}>
            {link.seite ? `${link.seite}: ` : null}{link.explorer}
            <ExternalLink aria-hidden="true" className="size-4 shrink-0" />
            <span className="sr-only">(öffnet einen neuen Tab)</span>
          </a>
        ))}
      </div>
      <dl className="text-[0.9375rem]">
        <dt className="inline font-medium">In deinen Daten steht: </dt>
        <dd className="inline tabular-nums">{mengen.join(', ')}, {datumUhrzeit(vorgang.zeit)} ({uhrzeitUtc(vorgang.zeit)} UTC).</dd>
      </dl>
      <p className="text-[0.9375rem] text-ink-muted">
        Vergleiche dort Menge und Tag. Die Uhrzeit steht oft in UTC. Hat eine Börse viele Auszahlungen gesammelt, stehen dort mehrere Empfänger; diese Überweisung ist dann eine davon.
      </p>
      {links.length > 1 && vonSymbol === nachSymbol ? (
        <Hinweis art="warnung">
          Abgang und Zugang haben verschiedene Nummern. Bei einer direkten Überweisung wäre es dieselbe. Sieh dir beide an: Vielleicht gehören sie nicht zusammen.
        </Hinweis>
      ) : null}
    </section>
  )
}
