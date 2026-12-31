import { useMutation, useQuery } from '@tanstack/react-query'
import { useState, type ReactNode } from 'react'
import { boerseAbfrage, brichAbrufAb, entferneSchluessel, merkeSchluessel, starteAbruf } from '../api/abfragen.ts'
import type { Boerse, Boersenlage, Importergebnis } from '../api/typen.ts'
import { eingabefeld, Fehler, Hinweis, Karte, Knopf, Laedt } from '../ui/Bausteine.tsx'
import { datumUhrzeit } from '../ui/format.ts'
import { Vorschau } from './Vorschau.tsx'

const aussen = (adresse: string, text: string) => <a href={adresse} target="_blank" rel="noreferrer">{text}</a>

const einrichten: Record<Boerse, { schritte: ReactNode[]; zwei: boolean; hinweis?: string }> = {
  Binance: {
    zwei: true,
    schritte: [
      'Auf binance.com anmelden und im Profil „API Management“ öffnen.',
      '„Create API“ und „System generated“ wählen, Namen vergeben und bestätigen.',
      'Nur „Enable Reading“ angehakt lassen. Damit kann niemand handeln oder etwas abheben.',
      'Beide Schlüssel hier eintragen. Den geheimen zeigt Binance nur einmal.',
    ],
  },
  'bitcoin.de': {
    zwei: true,
    schritte: [
      <>Auf bitcoin.de anmelden und die {aussen('https://www.bitcoin.de/de/userprofile/tapi', 'Einstellungen der Trading-API')} öffnen.</>,
      'Einen neuen Schlüssel nur für diese Anwendung anlegen.',
      'Nur „showAccountInfo“, „showAccountLedger“ und „showPermissions“ anhaken. Damit kann niemand handeln oder etwas abheben.',
      'Beide Schlüssel hier eintragen. Den geheimen zeigt bitcoin.de nur einmal.',
    ],
  },
  Bitpanda: {
    zwei: false,
    schritte: [
      <>Bei Bitpanda anmelden und die {aussen('https://app.bitpanda.com/my-account/apikey', 'API-Schlüssel')} öffnen.</>,
      'Einen neuen Schlüssel anlegen und einen Namen vergeben.',
      'Nur „balance“, „transaction“ und „trading“ anhaken. „trading“ zeigt nur Namen und Kurse; handeln könnte erst „trading-write“.',
      'Den Schlüssel hier eintragen. Bitpanda zeigt ihn nur einmal.',
    ],
    hinweis: 'Ein Schlüssel von Bitpanda gilt höchstens ein Jahr. Danach hier einfach einen neuen eintragen.',
  },
}

export function BoersenAbruf({ wallet, boerse, onFertig }: { wallet: string; boerse: Boerse; onFertig: (e: Importergebnis | null) => void }) {
  const abfrage = useQuery(boerseAbfrage(wallet))
  const abbrechen = useMutation({ mutationFn: () => brichAbrufAb(wallet) })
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
    ? <Start wallet={wallet} boerse={boerse} lage={abfrage.data} seit={schluesselSeit} onStart={() => onFertig(null)} />
    : <Einrichten wallet={wallet} boerse={boerse} />
}

function Start({ wallet, boerse, lage, seit, onStart }: { wallet: string; boerse: Boerse; lage: Boersenlage; seit: string; onStart: () => void }) {
  const [ab, setAb] = useState(lage.ab)
  const starten = useMutation({ mutationFn: () => starteAbruf(wallet, ab), onMutate: onStart })
  const entfernen = useMutation({ mutationFn: () => entferneSchluessel(wallet) })
  const fehler = starten.error ?? entfernen.error
  return (
    <Karte className="grid gap-4 p-4 sm:p-5">
      {lage.lauf?.fehler ? <Fehler fehler={new Error(lage.lauf.fehler)} /> : null}
      <form className="grid justify-items-start gap-4" onSubmit={(e) => { e.preventDefault(); starten.mutate() }}>
        <label className="grid gap-1 text-sm text-ink-muted">
          Bewegungen ab
          <input type="date" required value={ab} onChange={(e) => setAb(e.target.value)} className={eingabefeld} />
        </label>
        <p className="text-[0.9375rem] text-ink-muted">Vorgeschlagen ist zwei Wochen vor dem letzten Eintrag, damit nichts durchrutscht. Doppeltes wird erkannt.{boerse === 'bitcoin.de' ? ' Bewegungen von heute nennt bitcoin.de meist erst morgen.' : ''}</p>
        <Knopf type="submit" art="haupt" disabled={ab === '' || starten.isPending}>Von {boerse} holen</Knopf>
      </form>
      {fehler ? <Fehler fehler={fehler} /> : null}
      <div className="flex flex-wrap items-center gap-x-4 border-t border-line pt-3 text-sm text-ink-muted">
        Leseschlüssel eingetragen am {datumUhrzeit(seit)}
        <Knopf art="leise" groesse="klein" disabled={entfernen.isPending} onClick={() => entfernen.mutate()}>Schlüssel entfernen</Knopf>
      </div>
    </Karte>
  )
}

function Einrichten({ wallet, boerse }: { wallet: string; boerse: Boerse }) {
  const { schritte, zwei, hinweis } = einrichten[boerse]
  const [schluessel, setSchluessel] = useState('')
  const [geheimnis, setGeheimnis] = useState('')
  const merken = useMutation({ mutationFn: () => merkeSchluessel(wallet, schluessel, geheimnis) })
  return (
    <Karte className="grid gap-4 p-4 sm:p-5">
      <h2 className="text-lg">Einmal einen Leseschlüssel anlegen</h2>
      <ol className="grid list-decimal gap-1.5 pl-5">
        {schritte.map((s, i) => <li key={i}>{s}</li>)}
      </ol>
      <form className="grid gap-4" onSubmit={(e) => { e.preventDefault(); merken.mutate() }}>
        {zwei ? (
          <label className="grid gap-1 text-sm text-ink-muted">
            API-Schlüssel (API Key)
            <input value={schluessel} onChange={(e) => setSchluessel(e.target.value)} className={eingabefeld} autoComplete="off" spellCheck={false} />
          </label>
        ) : null}
        <label className="grid gap-1 text-sm text-ink-muted">
          {zwei ? 'Geheimer Schlüssel (Secret Key)' : 'API-Schlüssel'}
          <input type="password" value={geheimnis} onChange={(e) => setGeheimnis(e.target.value)} className={eingabefeld} autoComplete="new-password" spellCheck={false} />
        </label>
        {merken.isError ? <Fehler fehler={merken.error} /> : null}
        <Knopf type="submit" art="haupt" className="justify-self-start" disabled={(zwei && schluessel.trim() === '') || geheimnis.trim() === '' || merken.isPending}>{merken.isPending ? 'Wird geprüft …' : 'Prüfen und merken'}</Knopf>
      </form>
      <Hinweis>Der Schlüssel wird verschlüsselt aufbewahrt, nie wieder angezeigt und steht in keiner Sicherung. Darf er mehr als lesen, wird er abgelehnt.{hinweis ? ` ${hinweis}` : ''}</Hinweis>
    </Karte>
  )
}
