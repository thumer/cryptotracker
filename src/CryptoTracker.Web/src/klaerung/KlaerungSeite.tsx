import { useMutation, useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { ChevronRight, CircleCheck, StickyNote } from 'lucide-react'
import { useState } from 'react'
import { holeKurse, importAbfrage, klaerungAbfrage, ordneEin, setzeFrage } from '../api/abfragen.ts'
import type { Einordnung, KlaerungArt, Klaerpunkt } from '../api/typen.ts'
import { Auswahl, CoinName, Fehler, Karte, Knopf, Laedt } from '../ui/Bausteine.tsx'
import { anzahl, datum, euro, menge } from '../ui/format.ts'
import { ausWahl, einstufungen, verwendungen } from './einstufungen.ts'
import { OffeneWege } from './OffeneWege.tsx'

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
  const { notizen, offen, erledigt, fehlendeKurse, eingeordnet, offeneWege, erledigteNotizen } = abfrage.data
  const nichts = notizen.length + offen.length + offeneWege.length + fehlendeKurse.length === 0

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
          {notizen.map((n) => <Frage key={n.titel} {...n} />)}
        </section>
      ) : null}

      {offeneWege.length > 0 ? <OffeneWege wege={offeneWege} /> : null}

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
        <FehlendeKurse kurse={fehlendeKurse} />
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

      {eingeordnet.length > 0 ? <Eingeordnet liste={eingeordnet} /> : null}

      {erledigteNotizen.length > 0 ? (
        <details className="group">
          <summary className="flex min-h-11 w-fit items-center gap-1.5 rounded-control font-medium text-ink-muted hover:text-ink">
            <ChevronRight aria-hidden="true" className="size-4 transition-transform group-open:rotate-90" />
            {anzahl(erledigteNotizen.length, 'erledigte Frage', 'erledigte Fragen')}
          </summary>
          <div className="mt-3 grid gap-3">
            {erledigteNotizen.map((n) => <Frage key={n.titel} {...n} erledigt />)}
          </div>
        </details>
      ) : null}
    </div>
  )
}

function Frage({ titel, text, erledigt = false }: { titel: string; text: string; erledigt?: boolean }) {
  const setzen = useMutation({ mutationFn: () => setzeFrage(titel, !erledigt) })
  const Zeichen = erledigt ? CircleCheck : StickyNote
  return (
    <Karte className="flex flex-wrap items-start gap-3 p-4 sm:flex-nowrap sm:p-5">
      <Zeichen aria-hidden="true" className={`mt-0.5 size-5 shrink-0 ${erledigt ? 'text-accent' : 'text-warning'}`} />
      <div className="min-w-0 flex-1">
        <h3>{titel}</h3>
        <p className="text-ink-muted">{text}</p>
        {setzen.isError ? <Fehler fehler={setzen.error} /> : null}
      </div>
      <Knopf art="leise" groesse="klein" disabled={setzen.isPending} onClick={() => setzen.mutate()} aria-label={`${erledigt ? 'Wieder öffnen' : 'Erledigt'}: ${titel}`}>
        {erledigt ? 'Wieder öffnen' : 'Erledigt'}
      </Knopf>
    </Karte>
  )
}

function FehlendeKurse({ kurse }: { kurse: string[] }) {
  const holen = useMutation({ mutationFn: holeKurse })
  return (
    <section className="grid justify-items-start gap-3">
      <h2>Fehlende Tageskurse</h2>
      <p className="text-ink-muted">{kurse.join(', ')}</p>
      <Knopf onClick={() => holen.mutate()} disabled={holen.isPending}>{holen.isPending ? 'Wird geholt …' : 'Kurse holen'}</Knopf>
      {holen.isError ? <Fehler fehler={holen.error} /> : null}
      {holen.isSuccess && holen.data > 0 ? <p role="status">{anzahl(holen.data, 'Kurs war', 'Kurse waren')} nicht zu bekommen.</p> : null}
    </section>
  )
}

/** Legt fest, was ein Ein- oder Ausgang war: eine Überweisung zwischen eigenen Wallets oder etwas anderes. */
function Einordnen({ punkt }: { punkt: Klaerpunkt }) {
  const wallets = useQuery(importAbfrage)
  const [wahl, setWahl] = useState('')
  const speichern = useMutation({
    mutationFn: () => ordneEin(punkt.vorgangId, ausWahl(wahl)),
  })
  const eingang = punkt.eingang === true
  const eigene = (wallets.data?.wallets ?? []).filter((w) => w.person !== punkt.person || w.anzeige !== punkt.walletname)
  return (
    <form className="grid gap-3 px-4 pb-4 sm:flex sm:flex-wrap sm:items-end sm:px-5" onSubmit={(e) => { e.preventDefault(); speichern.mutate() }}>
      <div className="min-w-0 sm:w-96">
        <Auswahl titel={eingang ? 'Woher kam das?' : 'Wohin ging das?'} wert={wahl} onWahl={setWahl} wahl={verwendungen(eingang, eigene)} />
      </div>
      <Knopf type="submit" disabled={wahl === '' || speichern.isPending}>Festlegen</Knopf>
      {speichern.isError ? <div className="w-full"><Fehler fehler={speichern.error} /></div> : null}
    </form>
  )
}

function Eingeordnet({ liste }: { liste: Einordnung[] }) {
  const oeffnen = useMutation({ mutationFn: (id: string) => ordneEin(id, {}) })
  return (
    <details className="group">
      <summary className="flex min-h-11 w-fit items-center gap-1.5 rounded-control font-medium text-ink-muted hover:text-ink">
        <ChevronRight aria-hidden="true" className="size-4 transition-transform group-open:rotate-90" />
        {anzahl(liste.length, 'Bewegung', 'Bewegungen')} hier von dir eingeordnet
      </summary>
      {oeffnen.isError ? <Fehler fehler={oeffnen.error} /> : null}
      <Karte className="mt-3">
        <ul>
          {liste.map((e) => (
            <li key={e.vorgangId} className="flex flex-wrap items-center gap-x-4 gap-y-1 border-b border-line px-4 py-2 last:border-b-0 sm:px-5">
              <span className="w-24 text-ink-muted tabular-nums">{datum(e.tag)}</span>
              <span className="inline-flex items-center gap-1.5 tabular-nums">{menge(e.menge)} <CoinName symbol={e.symbol} /></span>
              <span className="min-w-0 flex-1 text-ink-muted">
                {e.person}: {e.walletname}, {e.gegenwallet ? `${e.eingang ? 'von' : 'an'} ${e.gegenwallet}` : e.einstufung ? einstufungen[e.einstufung] : ''}
              </span>
              <Knopf art="leise" groesse="klein" disabled={oeffnen.isPending} onClick={() => oeffnen.mutate(e.vorgangId)}>Wieder öffnen</Knopf>
            </li>
          ))}
        </ul>
      </Karte>
    </details>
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
            {p.art === 'NichtEingeordnet' ? <Einordnen punkt={p} /> : null}
          </li>
        ))}
      </ul>
    </Karte>
  ))
}
