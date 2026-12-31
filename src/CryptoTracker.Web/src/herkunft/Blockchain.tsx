import type { Vorgangszeile } from '../api/typen.ts'
import { Hinweis, knopfAussehen } from '../ui/Bausteine.tsx'
import { datumUhrzeit, menge, uhrzeitUtc } from '../ui/format.ts'
import { AnAdresse, Aussen } from './Angaben.tsx'

/** Der Weg zur echten Überweisung und die eigenen Angaben zum Danebenhalten. */
export function Blockchain({ vorgang }: { vorgang: Vorgangszeile }) {
  const { links, nurIntern, empfaenger, vonSymbol, vonMenge, nachSymbol, nachMenge } = vorgang
  if (links.length === 0 && !empfaenger)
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
          <Aussen key={link.adresse} adresse={link.adresse} className={knopfAussehen()}>{link.seite ? `${link.seite}: ` : null}{link.explorer}</Aussen>
        ))}
      </div>
      {empfaenger ? <AnAdresse empfaenger={empfaenger} /> : null}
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
