import { useMutation, useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { useState } from 'react'
import { importAbfrage, merkeStand, trageEin } from '../api/abfragen.ts'
import type { Einstufung, OffenerWeg } from '../api/typen.ts'
import { heute } from '../import/Zeitraumfelder.tsx'
import { Auswahl, CoinName, eingabefeld, Fehler, Karte, Knopf } from '../ui/Bausteine.tsx'
import { datum, euro, menge } from '../ui/format.ts'
import { einstufungen, moeglich } from './einstufungen.ts'

/** Stellen, an denen der Weg von Coins abreißt. Jede lässt sich hier schließen; von selbst geschieht nichts. */
export function OffeneWege({ wege }: { wege: OffenerWeg[] }) {
  return (
    <section className="grid grid-cols-1 gap-3">
      <div>
        <h2>Offene Wege</h2>
        <p className="text-ink-muted">Hier reißt der Weg von Coins ab. Verbinde sie mit einem Wallet oder sag, dass sie weg sind. Zurücknehmen kannst du beides unter „Einlesen“.</p>
      </div>
      <Karte>
        <ul>
          {wege.map((w) => (
            <li key={`${w.art}-${w.vorgangId ?? w.wallet}-${w.symbol}`} className="border-b border-line p-4 last:border-b-0 sm:px-5">
              <Weg weg={w} />
            </li>
          ))}
        </ul>
      </Karte>
    </section>
  )
}

function Weg({ weg: w }: { weg: OffenerWeg }) {
  const [form, setForm] = useState<'verbinden' | 'art' | null>(null)
  const rest = w.art === 'Rest'
  const da = useMutation({ mutationFn: () => merkeStand(w.wallet, heute(), [{ symbol: w.symbol, menge: w.menge }], 'Liegt noch dort') })
  return (
    <div className="grid grid-cols-1 gap-3">
      <div>
        <p className="flex flex-wrap items-center gap-x-2">
          <span className="inline-flex items-center gap-1.5 font-semibold tabular-nums">{menge(w.menge)} <CoinName symbol={w.symbol} /></span>
          <span>{rest ? 'liegen geblieben' : 'fehlen'}: {w.person}, {w.walletname}</span>
          {w.wert !== null ? <span className="text-ink-muted tabular-nums">heute {euro(w.wert)} wert</span> : null}
        </p>
        <p className="text-[0.9375rem] text-ink-muted">
          {rest
            ? <>Seit {datum(w.tag)} hat sich hier nichts mehr bewegt, und von diesem Wallet gibt es keine Liste. <Link to="/herkunft" search={{ wallet: w.wallet, symbol: w.symbol, topf: undefined }}>Weg ansehen</Link> · <Link to="/wallet" search={{ wallet: w.wallet, symbol: w.symbol }}>Hinein und heraus</Link></>
            : <>Am {datum(w.tag)} ging hier mehr weg, als da war. <Link to="/vorgaenge/$id" params={{ id: w.vorgangId ?? '' }}>Vorgang ansehen</Link></>}
        </p>
      </div>
      {form ? <Schliessen key={form} weg={w} form={form} onZu={() => setForm(null)} /> : (
        <div className="flex flex-wrap gap-2">
          <Knopf groesse="klein" onClick={() => setForm('verbinden')}>Mit Wallet verbinden</Knopf>
          <Knopf groesse="klein" onClick={() => setForm('art')}>{rest ? 'Ist weg' : 'Kam von woanders'}</Knopf>
          {rest ? <Knopf groesse="klein" disabled={da.isPending} onClick={() => da.mutate()}>Liegt noch dort</Knopf> : null}
        </div>
      )}
      {da.isError ? <Fehler fehler={da.error} /> : null}
    </div>
  )
}

function Schliessen({ weg: w, form, onZu }: { weg: OffenerWeg; form: 'verbinden' | 'art'; onZu: () => void }) {
  const eingang = w.art === 'Fehlt'
  const wallets = useQuery({ ...importAbfrage, enabled: form === 'verbinden' })
  const [wahl, setWahl] = useState(form === 'art' && !eingang ? 'Verloren' : '')
  const [tag, setTag] = useState(w.tag)
  const [uhrzeit, setUhrzeit] = useState(w.uhrzeit.slice(0, 5))
  const [kommentar, setKommentar] = useState('')
  const speichern = useMutation({
    mutationFn: () => trageEin({
      wallet: w.wallet, eingang, tag, uhrzeit: `${uhrzeit}:00`, coin: w.symbol, menge: w.menge, gebuehr: 0,
      einstufung: form === 'art' ? (wahl as Einstufung) : null, gegenwallet: form === 'verbinden' ? wahl : null, kommentar, transaktionsnummer: '', adresse: '',
    }),
  })
  return (
    <form className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4" onSubmit={(e) => { e.preventDefault(); speichern.mutate() }}>
      <div className="min-w-0 sm:col-span-2">
        <Auswahl titel={eingang ? 'Woher kamen sie?' : form === 'verbinden' ? 'Wohin gingen sie?' : 'Was ist passiert?'} wert={wahl} onWahl={setWahl}
          wahl={[
            { wert: '', text: 'Bitte wählen' },
            ...(form === 'art'
              ? moeglich(eingang).map((e) => ({ wert: e as string, text: einstufungen[e] }))
              : (wallets.data?.wallets ?? []).filter((x) => x.name !== w.wallet).map((x) => ({ wert: x.name, text: `${x.anzeige} (${x.person})` }))),
          ]} />
      </div>
      <label className="grid min-w-0 gap-1 text-sm text-ink-muted">
        Tag
        <input type="date" required min="2009-01-01" max={heute()} value={tag} onChange={(e) => setTag(e.target.value)} className={eingabefeld} />
      </label>
      <label className="grid min-w-0 gap-1 text-sm text-ink-muted">
        Uhrzeit, ungefähr reicht
        <input type="time" required value={uhrzeit} onChange={(e) => setUhrzeit(e.target.value)} className={eingabefeld} />
      </label>
      <label className="grid min-w-0 gap-1 text-sm text-ink-muted sm:col-span-2 lg:col-span-4">
        Kommentar (wenn du magst)
        <input maxLength={300} value={kommentar} onChange={(e) => setKommentar(e.target.value)} placeholder="zum Beispiel: beim Handeln verloren, nicht mehr belegt" className={eingabefeld} />
      </label>
      {form === 'verbinden' ? <p className="text-sm text-ink-muted sm:col-span-2 lg:col-span-4">Fehlt das Wallet in der Liste, leg es unter <Link to="/importieren">Einlesen</Link> an.</p> : null}
      {wallets.isError ? <div className="sm:col-span-2 lg:col-span-4"><Fehler fehler={wallets.error} /></div> : null}
      {speichern.isError ? <div className="sm:col-span-2 lg:col-span-4"><Fehler fehler={speichern.error} /></div> : null}
      <div className="flex flex-wrap gap-3 sm:col-span-2 lg:col-span-4">
        <Knopf type="submit" art="haupt" disabled={wahl === '' || speichern.isPending}>Festlegen</Knopf>
        <Knopf onClick={onZu}>Abbrechen</Knopf>
      </div>
    </form>
  )
}
