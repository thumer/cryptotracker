import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import { trageEin } from '../api/abfragen.ts'
import type { Importergebnis, Importwallet } from '../api/typen.ts'
import { ausWahl, verwendungen } from '../klaerung/einstufungen.ts'
import { Auswahl, eingabefeld, Fehler, Karte, Knopf, Umschalter, Zahlenfeld } from '../ui/Bausteine.tsx'
import { heute } from './Zeitraumfelder.tsx'

/** Für das, wovon es keine Liste mehr gibt, etwa weil die Börse zugesperrt hat. */
export function Eintragen({ wallet, wallets, onFertig }: { wallet: Importwallet; wallets: Importwallet[]; onFertig: (e: Importergebnis | null) => void }) {
  const [eingang, setEingang] = useState(false)
  const [wahl, setWahl] = useState('')
  const [tag, setTag] = useState('')
  const [uhrzeit, setUhrzeit] = useState('12:00')
  const [coin, setCoin] = useState('BTC')
  const [menge, setMenge] = useState<number | null>(null)
  const [gebuehr, setGebuehr] = useState<number | null>(null)
  const [kommentar, setKommentar] = useState('')
  const [transaktionsnummer, setTransaktionsnummer] = useState('')
  const [adresse, setAdresse] = useState('')
  const [unlesbar, setUnlesbar] = useState(false)
  const speichern = useMutation({
    mutationFn: () => {
      const { einstufung = null, gegenwallet = null } = ausWahl(wahl)
      return trageEin({
        wallet: wallet.name, eingang, tag, uhrzeit: `${uhrzeit}:00`, coin, menge: menge ?? 0, gebuehr: eingang ? 0 : (gebuehr ?? 0),
        einstufung, gegenwallet, kommentar, transaktionsnummer, adresse,
      })
    },
    onSuccess: (e) => { setMenge(null); setGebuehr(null); setKommentar(''); setTransaktionsnummer(''); setAdresse(''); setWahl(''); onFertig(e) },
  })

  return (
    <Karte className="p-4 sm:p-5">
      <form
        className="grid grid-cols-1 gap-4"
        onSubmit={(e) => {
          e.preventDefault()
          onFertig(null)
          // Sonst ginge eine vertippte Gebühr still als null durch.
          const falsch = e.currentTarget.querySelector<HTMLInputElement>('input[aria-invalid=true]')
          setUnlesbar(falsch !== null)
          if (falsch) falsch.focus()
          else speichern.mutate()
        }}
      >
        <div>
          <h2>Selbst eintragen</h2>
          <p className="mt-1 text-ink-muted">Für alles, wovon es keine Liste mehr gibt, zum Beispiel weil die Börse nicht mehr besteht. Ist beim Handeln weniger übrig geblieben, trag den Unterschied als „Weggegangen“ und „Verloren“ ein.</p>
        </div>
        <Umschalter titel="Richtung" wert={eingang ? 'ein' : 'aus'} onWahl={(w) => { setEingang(w === 'ein'); setWahl('') }}
          wahl={[{ wert: 'aus', text: 'Weggegangen' }, { wert: 'ein', text: 'Dazugekommen' }]} />
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <label className="grid min-w-0 gap-1 text-sm text-ink-muted">
            Tag
            <input type="date" required min="2009-01-01" max={heute()} value={tag} onChange={(e) => setTag(e.target.value)} className={eingabefeld} />
          </label>
          <label className="grid min-w-0 gap-1 text-sm text-ink-muted">
            Uhrzeit, ungefähr reicht
            <input type="time" required value={uhrzeit} onChange={(e) => setUhrzeit(e.target.value)} className={eingabefeld} />
          </label>
          <label className="grid min-w-0 gap-1 text-sm text-ink-muted">
            Coin
            <input required maxLength={12} autoComplete="off" value={coin} onChange={(e) => setCoin(e.target.value.toUpperCase())} className={eingabefeld} />
          </label>
          <label className="grid min-w-0 gap-1 text-sm text-ink-muted">
            {eingang ? 'Menge' : 'Menge ohne Gebühr'}
            <Zahlenfeld required wert={menge} onWert={setMenge} einheit={coin} />
          </label>
          {eingang ? null : (
            <label className="grid min-w-0 gap-1 text-sm text-ink-muted">
              Gebühr (wenn es eine gab)
              <Zahlenfeld wert={gebuehr} onWert={setGebuehr} einheit={coin} />
            </label>
          )}
          <Auswahl titel={eingang ? 'Woher kam das?' : 'Wohin ging das?'} wert={wahl} onWahl={setWahl} wahl={verwendungen(eingang, wallets.filter((w) => w.name !== wallet.name))} />
        </div>
        <label className="grid gap-1 text-sm text-ink-muted">
          Kommentar
          <input maxLength={300} value={kommentar} onChange={(e) => setKommentar(e.target.value)} placeholder="zum Beispiel: Verlust durch Handeln, nicht mehr belegt" className={eingabefeld} />
        </label>
        <details>
          <summary className="flex min-h-11 w-fit items-center rounded-control font-medium text-ink-muted hover:text-ink">Transaktionsnummer und Adresse, wenn du sie hast</summary>
          <div className="mt-2 grid grid-cols-1 gap-4">
            <label className="grid gap-1 text-sm text-ink-muted">
              Transaktionsnummer
              <input maxLength={300} autoComplete="off" value={transaktionsnummer} onChange={(e) => setTransaktionsnummer(e.target.value)} className={eingabefeld} />
            </label>
            <label className="grid gap-1 text-sm text-ink-muted">
              Adresse, an die es ging
              <input maxLength={300} autoComplete="off" value={adresse} onChange={(e) => setAdresse(e.target.value)} className={eingabefeld} />
            </label>
          </div>
        </details>
        {unlesbar ? <Fehler fehler={new Error('Eine Menge ist nicht zu lesen. Bitte zum Beispiel 1.234,567 schreiben.')} /> : null}
        {speichern.isError ? <Fehler fehler={speichern.error} /> : null}
        <Knopf type="submit" art="haupt" className="justify-self-start" disabled={wahl === '' || tag === '' || menge === null || speichern.isPending}>{speichern.isPending ? 'Wird gespeichert …' : 'Eintragen'}</Knopf>
      </form>
    </Karte>
  )
}
