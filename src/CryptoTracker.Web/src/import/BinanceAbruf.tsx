import { useMutation, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { binanceAbfrage, brichBinanceAb, entferneBinance, merkeBinance, starteBinance } from '../api/abfragen.ts'
import type { Binancelage, Importergebnis } from '../api/typen.ts'
import { eingabefeld, Fehler, Hinweis, Karte, Knopf, Laedt } from '../ui/Bausteine.tsx'
import { datumUhrzeit } from '../ui/format.ts'
import { Vorschau } from './Vorschau.tsx'

export function BinanceAbruf({ wallet, onFertig }: { wallet: string; onFertig: (e: Importergebnis | null) => void }) {
  const abfrage = useQuery(binanceAbfrage(wallet))
  const abbrechen = useMutation({ mutationFn: () => brichBinanceAb(wallet) })
  if (abfrage.isPending) return <Laedt />
  if (abfrage.isError) return <Fehler fehler={abfrage.error} />
  const { lauf, schluesselSeit } = abfrage.data

  if (lauf?.vorschau)
    return <Vorschau key={lauf.vorschau.id} vorschau={lauf.vorschau} zeitraum={lauf.zeitraum} onFertig={(e) => { onFertig(e); abbrechen.mutate() }} onZurueck={() => abbrechen.mutate()} />
  if (lauf?.laeuft)
    return (
      <Karte className="grid gap-3 p-4 sm:p-5">
        <p role="status" className="font-medium">{lauf.schritt} …</p>
        <progress value={lauf.fertig} max={Math.max(1, lauf.gesamt)} aria-label={lauf.schritt} className="h-2 w-full accent-accent" />
        <p className="text-sm text-ink-muted">Das kann ein paar Minuten dauern. Du kannst die Seite inzwischen verlassen.</p>
        <Knopf className="justify-self-start" disabled={abbrechen.isPending} onClick={() => abbrechen.mutate()}>Abbrechen</Knopf>
      </Karte>
    )
  return schluesselSeit
    ? <Start wallet={wallet} lage={abfrage.data} seit={schluesselSeit} onStart={() => onFertig(null)} />
    : <Einrichten wallet={wallet} />
}

function Start({ wallet, lage, seit, onStart }: { wallet: string; lage: Binancelage; seit: string; onStart: () => void }) {
  const [ab, setAb] = useState(lage.ab)
  const starten = useMutation({ mutationFn: () => starteBinance(wallet, ab), onMutate: onStart })
  const entfernen = useMutation({ mutationFn: () => entferneBinance(wallet) })
  const fehler = starten.error ?? entfernen.error
  return (
    <Karte className="grid gap-4 p-4 sm:p-5">
      {lage.lauf?.fehler ? <Fehler fehler={new Error(lage.lauf.fehler)} /> : null}
      <form className="grid justify-items-start gap-4" onSubmit={(e) => { e.preventDefault(); starten.mutate() }}>
        <label className="grid gap-1 text-sm text-ink-muted">
          Bewegungen ab
          <input type="date" required value={ab} onChange={(e) => setAb(e.target.value)} className={eingabefeld} />
        </label>
        <p className="text-[0.9375rem] text-ink-muted">Vorgeschlagen ist zwei Wochen vor dem letzten Eintrag, damit nichts durchrutscht. Doppeltes wird erkannt.</p>
        <Knopf type="submit" art="haupt" disabled={ab === '' || starten.isPending}>Von Binance holen</Knopf>
      </form>
      {fehler ? <Fehler fehler={fehler} /> : null}
      <div className="flex flex-wrap items-center gap-x-4 border-t border-line pt-3 text-sm text-ink-muted">
        Leseschlüssel eingetragen am {datumUhrzeit(seit)}
        <Knopf art="leise" groesse="klein" disabled={entfernen.isPending} onClick={() => entfernen.mutate()}>Schlüssel entfernen</Knopf>
      </div>
    </Karte>
  )
}

function Einrichten({ wallet }: { wallet: string }) {
  const [schluessel, setSchluessel] = useState('')
  const [geheimnis, setGeheimnis] = useState('')
  const merken = useMutation({ mutationFn: () => merkeBinance(wallet, schluessel, geheimnis) })
  return (
    <Karte className="grid gap-4 p-4 sm:p-5">
      <h2 className="text-lg">Einmal einen Leseschlüssel anlegen</h2>
      <ol className="grid list-decimal gap-1.5 pl-5">
        <li>Auf binance.com anmelden und im Profil „API Management“ öffnen.</li>
        <li>„Create API“ und „System generated“ wählen, Namen vergeben und bestätigen.</li>
        <li>Nur „Enable Reading“ angehakt lassen. Damit kann niemand handeln oder etwas abheben.</li>
        <li>Beide Schlüssel hier eintragen. Den geheimen zeigt Binance nur einmal.</li>
      </ol>
      <form className="grid gap-4" onSubmit={(e) => { e.preventDefault(); merken.mutate() }}>
        <label className="grid gap-1 text-sm text-ink-muted">
          API-Schlüssel (API Key)
          <input value={schluessel} onChange={(e) => setSchluessel(e.target.value)} className={eingabefeld} autoComplete="off" spellCheck={false} />
        </label>
        <label className="grid gap-1 text-sm text-ink-muted">
          Geheimer Schlüssel (Secret Key)
          <input type="password" value={geheimnis} onChange={(e) => setGeheimnis(e.target.value)} className={eingabefeld} autoComplete="new-password" spellCheck={false} />
        </label>
        {merken.isError ? <Fehler fehler={merken.error} /> : null}
        <Knopf type="submit" art="haupt" className="justify-self-start" disabled={schluessel.trim() === '' || geheimnis.trim() === '' || merken.isPending}>{merken.isPending ? 'Wird geprüft …' : 'Prüfen und merken'}</Knopf>
      </form>
      <Hinweis>Der Schlüssel wird verschlüsselt aufbewahrt, nie wieder angezeigt und steht in keiner Sicherung. Darf er mehr als lesen, wird er abgelehnt.</Hinweis>
    </Karte>
  )
}
