import { useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { ChevronRight, CircleCheck, StickyNote } from 'lucide-react'
import { klaerungAbfrage } from '../api/abfragen.ts'
import type { KlaerungArt, Klaerpunkt } from '../api/typen.ts'
import { CoinName, Fehler, Karte, Laedt } from '../ui/Bausteine.tsx'
import { anzahl, datum, euro, menge } from '../ui/format.ts'

const erklaerung: Record<KlaerungArt, { titel: string; text: string }> = {
  NichtEingeordnet: { titel: 'Noch nicht eingeordnet', text: 'Es ist nicht klar, was das war: Kauf, Geschenk, Zahlung oder ein eigenes Wallet.' },
  BestandReichtNicht: { titel: 'Mehr weggegangen als da war', text: 'Ein Eingang fehlt. Für die fehlende Menge gelten Kosten von null, bis ein Beleg da ist.' },
  HerkunftUnbelegt: { titel: 'Zugang ohne Beleg', text: 'Ohne Beleg zählen diese Coins als Neubestand mit Kosten von null, sobald sie ab März 2021 dazukamen.' },
  VerbleibUnbekannt: { titel: 'Verbleib unbekannt', text: 'Die Coins sind ausgebucht. Ein Verlust wird dafür nicht angesetzt.' },
  KursFehlt: { titel: 'Kurs fehlt', text: 'Ohne den Kurs dieses Tages steht der Gewinn nicht fest.' },
  ZuordnungPasstNicht: { titel: 'Deine Festlegung passt nicht mehr', text: 'Die gewählten Coins sind nicht mehr in dieser Menge da. Bis du neu wählst, ergänzt die automatische Auswahl den Rest.' },
  AltbestandVerwendet: { titel: 'Altbestand wurde verwendet', text: 'Der Neubestand hat dafür nicht gereicht. Passt das so, dann bestätige die Auswahl im Vorgang.' },
}

export function KlaerungSeite() {
  const abfrage = useQuery(klaerungAbfrage)
  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  const { notizen, offen, erledigt, fehlendeKurse } = abfrage.data
  const nichts = notizen.length + offen.length + fehlendeKurse.length === 0

  return (
    <div className="grid max-w-4xl gap-8">
      <h1>Zu klären</h1>
      {nichts ? (
        <p className="flex items-center gap-2.5 text-lg">
          <CircleCheck aria-hidden="true" className="size-6 text-accent" />
          Es ist nichts offen.
        </p>
      ) : null}

      {notizen.length > 0 ? (
        <section className="grid gap-3">
          <h2>Offene Fragen</h2>
          {notizen.map((n) => (
            <Karte key={n.titel} className="flex gap-3 p-4 sm:p-5">
              <StickyNote aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-warning" />
              <div>
                <h3>{n.titel}</h3>
                <p className="text-ink-muted">{n.text}</p>
              </div>
            </Karte>
          ))}
        </section>
      ) : null}

      {offen.length > 0 ? (
        <section className="grid gap-3">
          <div>
            <h2>Wirkt sich noch aus</h2>
            <p className="text-ink-muted">Daran hängen heute noch Coins oder eine Steuer. Kleinigkeiten unter 5 € stehen nicht hier.</p>
          </div>
          <Gruppen punkte={offen} mitBetrag />
        </section>
      ) : null}

      {fehlendeKurse.length > 0 ? (
        <section>
          <h2>Fehlende Tageskurse</h2>
          <p className="text-ink-muted">{fehlendeKurse.join(', ')}</p>
        </section>
      ) : null}

      {erledigt.length > 0 ? (
        <details className="group">
          <summary className="flex min-h-11 w-fit items-center gap-1.5 rounded-control font-medium text-ink-muted hover:text-ink">
            <ChevronRight aria-hidden="true" className="size-4 transition-transform group-open:rotate-90" />
            {anzahl(erledigt.length, 'Hinweis', 'Hinweise')} ohne spürbare Folgen, nichts zu tun
          </summary>
          <div className="mt-3 grid gap-3">
            <Gruppen punkte={erledigt} />
          </div>
        </details>
      ) : null}
    </div>
  )
}

function Gruppen({ punkte, mitBetrag }: { punkte: Klaerpunkt[]; mitBetrag?: boolean }) {
  const arten = [...new Set(punkte.map((p) => p.art))]
  return arten.map((art) => (
    <Karte key={art} className="overflow-hidden">
      <div className="border-b border-line px-4 py-3 sm:px-5">
        <h3>{erklaerung[art].titel}</h3>
        <p className="text-[0.9375rem] text-ink-muted">{erklaerung[art].text}</p>
      </div>
      <ul>
        {punkte.filter((p) => p.art === art).map((p, i) => (
          <li key={`${p.vorgangId}-${i}`} className="border-b border-line last:border-b-0">
            <Link to="/vorgaenge/$id" params={{ id: p.vorgangId }}
              className="flex items-center gap-x-4 px-4 py-2.5 text-ink no-underline hover:bg-sunken hover:text-ink sm:px-5">
              <span className="flex min-w-0 flex-1 flex-wrap items-center gap-x-4">
                <span className="w-24 text-ink-muted tabular-nums">{datum(p.tag)}</span>
                <span className="inline-flex items-center gap-1.5 tabular-nums">
                  {menge(p.menge)} <CoinName symbol={p.symbol} />
                </span>
                <span className="text-ink-muted">{p.person}: {p.walletname}</span>
              </span>
              {mitBetrag ? <span className="text-right tabular-nums">{p.betroffen === null ? 'Wert unbekannt' : `betrifft ${euro(p.betroffen)}`}</span> : null}
              <ChevronRight aria-hidden="true" className="size-5 shrink-0 text-ink-faint" />
            </Link>
          </li>
        ))}
      </ul>
    </Karte>
  ))
}
