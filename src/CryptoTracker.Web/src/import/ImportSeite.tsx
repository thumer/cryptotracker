import { useMutation, useQuery } from '@tanstack/react-query'
import { getRouteApi, Link } from '@tanstack/react-router'
import { CalendarRange, CircleCheck, FileUp, ListChecks, Undo2 } from 'lucide-react'
import { useRef, useState } from 'react'
import { importAbfrage, legeWalletAn, pruefeDateien, verwirfImport } from '../api/abfragen.ts'
import type { Importeintrag, Importergebnis, Importuebersicht, Importvorschau, Importwallet } from '../api/typen.ts'
import { Auswahl, eingabefeld, Fehler, Hinweis, Karte, Knopf, knopfAussehen, Laedt, Umschalter } from '../ui/Bausteine.tsx'
import { cx } from '../ui/cx.ts'
import { anzahl, datum, datumUhrzeit, zeitraum } from '../ui/format.ts'
import { AnleitungDateien } from './Anleitung.tsx'
import { BoersenAbruf } from './BoersenAbruf.tsx'
import { Eintragen } from './Eintragen.tsx'
import { Vorschau } from './Vorschau.tsx'

const route = getRouteApi('/importieren')
const neuesWallet = '+'

export function ImportSeite() {
  const abfrage = useQuery(importAbfrage)
  const { wallet } = route.useSearch()
  const navigate = route.useNavigate()
  const [ergebnis, setErgebnis] = useState<Importergebnis | null>(null)
  const waehle = (name: string | undefined) => { setErgebnis(null); void navigate({ search: { wallet: name }, replace: true }) }

  return (
    <div className="grid max-w-4xl grid-cols-1 gap-6">
      <div>
        <h1>Einlesen</h1>
        <p className="mt-1.5 text-ink-muted">Neue Käufe, Verkäufe und Überweisungen kommen aus einer Datei oder direkt von der Börse. Was es schon gibt, wird erkannt. Gespeichert wird erst, wenn du es bestätigst.</p>
        <div className="mt-4 flex flex-wrap gap-3">
          <Link to="/zeitraeume" className={knopfAussehen()}><CalendarRange aria-hidden="true" className="size-4" />Was ist schon eingelesen?</Link>
          <Link to="/staende" className={knopfAussehen()}><ListChecks aria-hidden="true" className="size-4" />Stimmt der Stand?</Link>
        </div>
      </div>
      {abfrage.isPending ? <Laedt /> : abfrage.isError ? <Fehler fehler={abfrage.error} /> : (
        <>
          {ergebnis ? <Fertig ergebnis={ergebnis} /> : null}
          <Walletwahl daten={abfrage.data} wallet={wallet} onWahl={waehle} />
          <Quelle key={wallet} wallet={abfrage.data.wallets.find((w) => w.name === wallet)} wallets={abfrage.data.wallets} onFertig={setErgebnis} />
          <AnleitungDateien />
          <Bisherige importe={abfrage.data.importe} />
        </>
      )}
    </div>
  )
}

function Fertig({ ergebnis: e }: { ergebnis: Importergebnis }) {
  return (
    <Karte className="grid gap-3 p-4 sm:p-5">
      <p role="status" className="flex items-center gap-2.5 text-lg font-semibold">
        <CircleCheck aria-hidden="true" className="size-6 shrink-0 text-accent" />
        {e.gespeichert === 0 ? (e.adressen > 0 ? 'Adressen ergänzt' : 'Zeitraum gemerkt') : `${anzahl(e.gespeichert, 'Zeile', 'Zeilen')} gespeichert`}
      </p>
      {e.adressen > 0 ? <p>{anzahl(e.adressen, 'Überweisung hat', 'Überweisungen haben')} jetzt eine Adresse zum Nachsehen.</p> : null}
      {e.einzuordnen > 0 ? <p>Bei {anzahl(e.einzuordnen, 'Bewegung', 'Bewegungen')} ist noch offen, was es war.</p> : null}
      {e.kurseFehlen > 0 ? <p>{anzahl(e.kurseFehlen, 'Tageskurs fehlt', 'Tageskurse fehlen')} noch. Unter „Zu klären“ lassen sie sich nachholen.</p> : null}
      <div className="flex flex-wrap gap-3">
        {e.einzuordnen + e.kurseFehlen > 0 ? <Link to="/zu-klaeren" className={knopfAussehen('haupt')}>Zu klären ansehen</Link> : null}
        <Link to="/" className={knopfAussehen()}>Zum Bestand</Link>
      </div>
    </Karte>
  )
}

function Walletwahl({ daten, wallet, onWahl }: { daten: Importuebersicht; wallet: string | undefined; onWahl: (name: string | undefined) => void }) {
  const [neu, setNeu] = useState(false)
  const gewaehlt = daten.wallets.find((w) => w.name === wallet)
  return (
    <div className="grid gap-4">
      <div className="grid gap-1.5 sm:max-w-md">
        <Auswahl titel="Für welches Wallet?" wert={neu ? neuesWallet : (gewaehlt?.name ?? '')}
          onWahl={(w) => { setNeu(w === neuesWallet); onWahl(w === neuesWallet || w === '' ? undefined : w) }}
          wahl={[
            { wert: '', text: 'Bitte wählen' },
            ...daten.wallets.map((w) => ({ wert: w.name, text: `${w.anzeige} (${w.person})` })),
            { wert: neuesWallet, text: 'Neues Wallet …' },
          ]} />
        {gewaehlt ? <p className="text-sm text-ink-muted">{gewaehlt.bis ? `Letzter Eintrag: ${datum(gewaehlt.bis)}` : 'Hier gibt es noch keine Einträge.'}</p> : null}
      </div>
      {neu ? <NeuesWallet personen={daten.personen} onAngelegt={(name) => { setNeu(false); onWahl(name) }} /> : null}
    </div>
  )
}

function NeuesWallet({ personen, onAngelegt }: { personen: string[]; onAngelegt: (name: string) => void }) {
  const [name, setName] = useState('')
  const [person, setPerson] = useState(personen[0] ?? '')
  const anlegen = useMutation({ mutationFn: () => legeWalletAn(name, person), onSuccess: onAngelegt })
  return (
    <Karte className="p-4 sm:p-5">
      <form className="grid gap-4 sm:max-w-md" onSubmit={(e) => { e.preventDefault(); anlegen.mutate() }}>
        <label className="grid gap-1 text-sm text-ink-muted">
          Name, zum Beispiel „Binance“ oder „Ledger neu“
          <input value={name} onChange={(e) => setName(e.target.value)} maxLength={60} className={eingabefeld} autoComplete="off" />
        </label>
        <Auswahl titel="Wem gehört es?" wert={person} onWahl={setPerson} wahl={personen.map((p) => ({ wert: p, text: p }))} />
        {anlegen.isError ? <Fehler fehler={anlegen.error} /> : null}
        <Knopf type="submit" art="haupt" className="justify-self-start" disabled={name.trim() === '' || anlegen.isPending}>Wallet anlegen</Knopf>
      </form>
    </Karte>
  )
}

function Quelle({ wallet, wallets, onFertig }: { wallet: Importwallet | undefined; wallets: Importwallet[]; onFertig: (e: Importergebnis | null) => void }) {
  const [weg, setWeg] = useState<'direkt' | 'datei' | 'selbst'>(wallet?.boerse ? 'direkt' : 'datei')
  if (!wallet) return null
  return (
    <div className="grid grid-cols-1 gap-4">
      <Umschalter titel="Weg" wert={weg} onWahl={setWeg}
        wahl={[...(wallet.boerse ? [{ wert: 'direkt' as const, text: `Direkt von ${wallet.boerse}` }] : []), { wert: 'datei', text: 'Aus Dateien' }, { wert: 'selbst', text: 'Selbst eintragen' }]} />
      {weg === 'selbst' ? <Eintragen wallet={wallet} wallets={wallets} onFertig={onFertig} /> : weg === 'direkt' && wallet.boerse ? <BoersenAbruf wallet={wallet.name} boerse={wallet.boerse} onFertig={onFertig} /> : <Dateien wallet={wallet.name} onFertig={onFertig} />}
    </div>
  )
}

function Dateien({ wallet, onFertig }: { wallet: string; onFertig: (e: Importergebnis | null) => void }) {
  const feld = useRef<HTMLInputElement>(null)
  const [drueber, setDrueber] = useState(false)
  const [vorschau, setVorschau] = useState<Importvorschau | null>(null)
  const lesen = useMutation({ mutationFn: (dateien: File[]) => pruefeDateien(wallet, dateien), onSuccess: setVorschau })
  const nimm = (liste: FileList | null) => {
    onFertig(null)
    if (liste && liste.length > 0) lesen.mutate([...liste])
    // Damit dieselbe Datei nach einer Änderung noch einmal gewählt werden kann.
    if (feld.current) feld.current.value = ''
  }

  if (vorschau) return <Vorschau key={vorschau.id} vorschau={vorschau} onFertig={(e) => { setVorschau(null); onFertig(e) }} onZurueck={() => setVorschau(null)} />
  return (
    <div className="grid grid-cols-1 gap-4">
      <div
        onDragOver={(e) => { e.preventDefault(); setDrueber(true) }} onDragLeave={() => setDrueber(false)}
        onDrop={(e) => { e.preventDefault(); setDrueber(false); if (!lesen.isPending) nimm(e.dataTransfer.files) }}
        className={cx('grid justify-items-center gap-3 rounded-card border-2 border-dashed px-4 py-10 text-center', drueber ? 'border-accent bg-accent-soft' : 'border-line-strong bg-surface')}
      >
        <FileUp aria-hidden="true" className="size-8 text-ink-faint" />
        <p className="max-sm:hidden">Dateien hierher ziehen, auch mehrere auf einmal</p>
        <Knopf art="haupt" disabled={lesen.isPending} onClick={() => feld.current?.click()}>{lesen.isPending ? 'Wird gelesen …' : 'Dateien wählen'}</Knopf>
        <input ref={feld} type="file" multiple accept=".csv,.xlsx" className="sr-only" tabIndex={-1} aria-label="Dateien wählen" onChange={(e) => nimm(e.target.files)} />
        <p className="text-sm text-ink-muted">CSV oder Excel, so wie sie von der Börse kommt</p>
      </div>
      {lesen.isError ? <Fehler fehler={lesen.error} /> : null}
    </div>
  )
}

function Bisherige({ importe }: { importe: Importeintrag[] }) {
  const zurueck = useMutation({ mutationFn: verwirfImport })
  const [frage, setFrage] = useState<string | null>(null)
  if (importe.length === 0) return null
  return (
    <section className="grid grid-cols-1 gap-3">
      <h2>Bisher eingelesen</h2>
      {zurueck.isError ? <Fehler fehler={zurueck.error} /> : null}
      <Karte>
        <ul>
          {importe.map((i) => (
            <li key={i.id} className="grid gap-3 border-b border-line px-4 py-3 last:border-b-0 sm:px-5">
              <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
                <div className="min-w-0">
                  <p className="font-medium">{i.walletname} ({i.person}): {anzahl(i.zeilen, 'Zeile', 'Zeilen')}</p>
                  <p className="text-sm break-words text-ink-muted">{zeitraum(i.von, i.bis)}, {i.quelle}, eingelesen am {datumUhrzeit(i.zeit)}</p>
                </div>
                {frage === i.id ? null : <Knopf groesse="klein" onClick={() => setFrage(i.id)}><Undo2 aria-hidden="true" className="size-4" />Zurücknehmen</Knopf>}
              </div>
              {frage === i.id ? (
                <Hinweis art="warnung">
                  <p>Diese Zeilen verschwinden wieder aus dem Bestand, auch was du bei ihnen eingeordnet hast.</p>
                  <div className="mt-3 flex flex-wrap gap-3">
                    <Knopf groesse="klein" disabled={zurueck.isPending} onClick={() => zurueck.mutate(i.id, { onSettled: () => setFrage(null) })}>Ja, zurücknehmen</Knopf>
                    <Knopf groesse="klein" art="leise" onClick={() => setFrage(null)}>Behalten</Knopf>
                  </div>
                </Hinweis>
              ) : null}
            </li>
          ))}
        </ul>
      </Karte>
    </section>
  )
}
