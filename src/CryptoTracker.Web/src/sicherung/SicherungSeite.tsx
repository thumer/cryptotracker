import { useMutation, useQuery } from '@tanstack/react-query'
import { Check, Clock, Download, HardDrive, KeyRound, TriangleAlert, type LucideIcon } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { legeZugangAn, nimmSchluessel, sicherungAbfrage, sperreZugang } from '../api/abfragen.ts'
import type { Sicherung, Sicherungslage } from '../api/typen.ts'
import { eingabefeld, Fehler, Hinweis, Karte, Knopf, Laedt } from '../ui/Bausteine.tsx'
import { cx } from '../ui/cx.ts'
import { datumUhrzeit } from '../ui/format.ts'
import { dateiname, erzeugeSchluesselpaar, kurzeKennung, speichereDatei, type Schluesselpaar } from './schluessel.ts'

const groesse = (bytes: number) => `${Math.max(1, Math.round(bytes / 1024)).toLocaleString('de-DE')}\u00a0KB`

export function SicherungSeite() {
  const abfrage = useQuery({ ...sicherungAbfrage, refetchInterval: 15_000 })
  return (
    <div className="grid max-w-3xl grid-cols-1 gap-6">
      <div>
        <h1>Sicherung</h1>
        <p className="mt-1.5 text-ink-muted">Die NAS holt jeden Tag alle Daten von diesem Rechner, auch die festgeschriebenen Nachweise. Was dort liegt, ist verschlüsselt; lesen kann es nur, wer deine Schlüsseldatei hat.</p>
      </div>
      {abfrage.isPending ? <Laedt /> : abfrage.isError ? <Fehler fehler={abfrage.error} /> : <Ansicht s={abfrage.data} />}
    </div>
  )
}

const lagen: Record<Sicherungslage, { titel: string; zeichen: LucideIcon; farbe: string }> = {
  NichtEingerichtet: { titel: 'Noch nicht eingerichtet', zeichen: HardDrive, farbe: 'text-ink-muted' },
  Wartet: { titel: 'Wartet auf die NAS', zeichen: Clock, farbe: 'text-accent' },
  Aktuell: { titel: 'Alles gesichert', zeichen: Check, farbe: 'text-accent' },
  Ueberfaellig: { titel: 'Die Sicherung ist überfällig', zeichen: TriangleAlert, farbe: 'text-warning' },
}

function Ansicht({ s }: { s: Sicherung }) {
  return (
    <>
      <Zustand s={s} />
      <Schluessel key={s.schluessel?.kennung} s={s} />
      {s.schluessel ? <Zugang key={s.zugang?.seit} s={s} /> : null}
      {s.zugang ? <AufDerNas port={s.zugang.port} /> : null}
      <Zurueckspielen />
    </>
  )
}

function Zustand({ s }: { s: Sicherung }) {
  const { titel, zeichen: Zeichen, farbe } = lagen[s.lage]
  const letzter = s.laeufe.find((l) => l.lesbar)
  return (
    <Karte className="grid gap-3 p-4 sm:p-5">
      <h2 className="flex items-center gap-2.5"><Zeichen aria-hidden="true" className={cx('size-6 shrink-0', farbe)} />{titel}</h2>
      <p>
        {letzter ? `Zuletzt abgeholt am ${datumUhrzeit(letzter.zeit)}, ${groesse(letzter.bytes)}. `
          : s.lage === 'NichtEingerichtet' ? 'Eingerichtet wird einmal, danach geht es von selbst. ' : 'Es ist noch keine Sicherung angekommen. '}
        {s.lage === 'Ueberfaellig' ? 'Läuft der Container auf der NAS, und war dieser Rechner am Abend an?' : s.lage === 'Wartet' ? 'Nach dem Start holt die NAS die erste sofort.' : null}
      </p>
      {s.zugang?.fehler ? <Hinweis art="warnung">{s.zugang.fehler}</Hinweis> : null}
      {s.laeufe.length > 1 ? (
        <details>
          <summary className="flex min-h-11 w-fit items-center font-medium text-ink-muted hover:text-ink">Frühere Sicherungen</summary>
          <ul className="grid gap-1 tabular-nums">
            {s.laeufe.map((l) => <li key={l.zeit}>{datumUhrzeit(l.zeit)}, {groesse(l.bytes)}{l.lesbar ? null : ' (mit einem früheren Schlüssel)'}</li>)}
          </ul>
        </details>
      ) : null}
    </Karte>
  )
}

function Schritt({ nr, titel, fertig, children }: { nr: number; titel: string; fertig?: boolean; children: ReactNode }) {
  return (
    <Karte className="grid grid-cols-1 gap-3 p-4 sm:p-5">
      <h2 className="flex items-center gap-2.5 text-lg">
        <span className={cx('grid size-7 shrink-0 place-items-center rounded-full text-sm tabular-nums', fertig ? 'bg-accent-soft text-accent' : 'bg-sunken text-ink-muted')}>
          {fertig ? <><Check aria-hidden="true" className="size-4" /><span className="sr-only">Erledigt:</span></> : nr}
        </span>
        {titel}
      </h2>
      {children}
    </Karte>
  )
}

function Schluessel({ s }: { s: Sicherung }) {
  const [paar, setPaar] = useState<Schluesselpaar | null>(null)
  const [abgelegt, setAbgelegt] = useState(false)
  const [neu, setNeu] = useState(false)
  const speichere = (p: Schluesselpaar) => speichereDatei(dateiname(p.kennung), new Blob([p.privat], { type: 'application/x-pem-file' }))
  const erzeugen = useMutation({ mutationFn: erzeugeSchluesselpaar, onSuccess: (p) => { setPaar(p); speichere(p) } })
  const verwenden = useMutation({ mutationFn: (p: Schluesselpaar) => nimmSchluessel(p.oeffentlich) })
  const fehler = erzeugen.error ?? verwenden.error

  return (
    <Schritt nr={1} titel="Schlüsseldatei" fertig={s.schluessel !== null}>
      {s.schluessel ? <p>Gesichert wird für den Schlüssel <span className="font-medium whitespace-nowrap tabular-nums">{kurzeKennung(s.schluessel.kennung)}</span>, seit {datumUhrzeit(s.schluessel.seit)}.</p> : null}
      {paar ? (
        <>
          <Hinweis art="warnung">
            <p className="font-medium">Ohne diese Datei sind die Sicherungen verloren.</p>
            <p className="mt-1">Leg <span className="font-medium wrap-anywhere">{dateiname(paar.kennung)}</span> an zwei Orten ab, zum Beispiel im Passwortmanager und auf einem USB-Stick. Nicht auf der NAS und nicht nur auf diesem Rechner.</p>
          </Hinweis>
          <label className="flex min-h-11 items-center gap-3">
            <input type="checkbox" checked={abgelegt} onChange={(e) => setAbgelegt(e.target.checked)} className="size-5 shrink-0 accent-accent" />
            Die Datei liegt an zwei Orten
          </label>
          <div className="flex flex-wrap gap-2">
            <Knopf art="haupt" disabled={!abgelegt || verwenden.isPending} onClick={() => verwenden.mutate(paar)}>Diesen Schlüssel verwenden</Knopf>
            <Knopf onClick={() => speichere(paar)}><Download aria-hidden="true" className="size-4" />Noch einmal speichern</Knopf>
          </div>
        </>
      ) : s.schluessel && !neu ? (
        <Knopf className="w-fit" onClick={() => setNeu(true)}>Neuen Schlüssel erzeugen …</Knopf>
      ) : (
        <>
          <p className="text-ink-muted">{neu
            ? 'Mit dem neuen Schlüssel gelten nur neue Sicherungen. Für die bisherigen brauchst du weiter die alte Datei.'
            : 'Der Schlüssel entsteht hier im Browser und wird als Datei gespeichert. Die Anwendung behält nur den Teil zum Verschlüsseln.'}</p>
          <div className="flex flex-wrap gap-2">
            <Knopf art="haupt" disabled={erzeugen.isPending} onClick={() => erzeugen.mutate()}><KeyRound aria-hidden="true" className="size-4" />{erzeugen.isPending ? 'Wird erzeugt …' : 'Schlüssel erzeugen'}</Knopf>
            {neu ? <Knopf onClick={() => setNeu(false)}>Abbrechen</Knopf> : null}
          </div>
        </>
      )}
      {fehler ? <Fehler fehler={fehler} /> : null}
    </Schritt>
  )
}

function Zugang({ s }: { s: Sicherung }) {
  const [adresse, setAdresse] = useState(s.zugang?.adresse ?? s.adressen[0] ?? '')
  const [neu, setNeu] = useState(false)
  const anlegen = useMutation({ mutationFn: () => legeZugangAn(adresse), onSuccess: (zip) => speichereDatei('cryptotracker-nas.zip', zip) })
  const sperren = useMutation({ mutationFn: sperreZugang })
  const fehler = anlegen.error ?? sperren.error

  return (
    <Schritt nr={2} titel="Zugang für die NAS" fertig={s.zugang !== null}>
      {s.zugang ? <p>Die NAS erreicht diesen Rechner unter <span className="font-medium wrap-anywhere">{s.zugang.adresse}</span>, Anschluss {s.zugang.port}. Angelegt am {datumUhrzeit(s.zugang.seit)}.</p> : null}
      {s.zugang && !neu ? (
        <div className="flex flex-wrap gap-2">
          <Knopf onClick={() => setNeu(true)}>Neu anlegen …</Knopf>
          <Knopf art="leise" disabled={sperren.isPending} onClick={() => sperren.mutate()}>Zugang sperren</Knopf>
        </div>
      ) : (
        <form className="grid gap-3" onSubmit={(e) => { e.preventDefault(); anlegen.mutate() }}>
          <p className="text-ink-muted">{neu
            ? 'Der bisherige Zugang gilt danach nicht mehr. Die neuen Dateien müssen auf die NAS.'
            : 'Du bekommst drei fertig ausgefüllte Dateien für die NAS. Ab dann ist im Heimnetz genau eines erreichbar: das Abholen der verschlüsselten Sicherung.'}</p>
          <label className="grid max-w-sm gap-1.5 font-medium">
            Adresse dieses Rechners im Heimnetz
            <input value={adresse} onChange={(e) => setAdresse(e.target.value)} autoComplete="off" spellCheck={false} aria-describedby="adresse-hilfe" className={cx(eingabefeld, 'font-normal')} />
            <span id="adresse-hilfe" className="text-sm font-normal text-ink-muted">Sie sollte gleich bleiben. Das stellst du im Router ein.</span>
          </label>
          <div className="flex flex-wrap gap-2">
            <Knopf type="submit" art="haupt" disabled={adresse.trim() === '' || anlegen.isPending}><Download aria-hidden="true" className="size-4" />Dateien für die NAS erzeugen</Knopf>
            {neu ? <Knopf onClick={() => setNeu(false)}>Abbrechen</Knopf> : null}
          </div>
        </form>
      )}
      {fehler ? <Fehler fehler={fehler} /> : null}
    </Schritt>
  )
}

const Befehl = ({ children }: { children: string }) => <code className="mt-1.5 block rounded-control bg-sunken px-3 py-2 text-sm wrap-anywhere whitespace-pre-wrap">{children}</code>

const AufDerNas = ({ port }: { port: number }) => (
  <Schritt nr={3} titel="Auf der NAS starten">
    <ol className="grid list-decimal gap-3 pl-5 [&>li]:min-w-0">
      <li>
        Diesen Rechner im Heimnetz erreichbar machen, einmal in einer PowerShell als Administrator:
        <Befehl>{`New-NetFirewallRule -DisplayName "Cryptotracker Sicherung" -Direction Inbound -Protocol TCP -LocalPort ${port} -RemoteAddress LocalSubnet -Profile Private -Action Allow`}</Befehl>
      </li>
      <li>Auf der NAS die Ordner <span className="font-medium wrap-anywhere">/volume1/docker/ct-backup</span> und <span className="font-medium wrap-anywhere">/volume2/Storage/Sicherungen/Cryptotracker</span> anlegen.</li>
      <li>Die drei Dateien aus <span className="font-medium">cryptotracker-nas.zip</span> in den ersten Ordner legen und die ZIP-Datei löschen. Sie enthält den Zugang.</li>
      <li>
        Den Container starten:
        <Befehl>cd /volume1/docker/ct-backup && docker-compose up -d</Befehl>
      </li>
    </ol>
    <p className="text-ink-muted">Danach steht oben nach wenigen Sekunden „Alles gesichert“. Die ausführliche Anleitung ist docs/SICHERUNG.md.</p>
  </Schritt>
)

const Zurueckspielen = () => (
  <Hinweis>
    <p className="font-medium text-ink">Zurückspielen</p>
    <p className="mt-1">Das geht ohne diese Anwendung, mit der Schlüsseldatei und dem Ordner auf der NAS. Es schreibt nur in einen neuen Ordner und rechnet danach jedes Jahr nach. Probier es nach dem Einrichten einmal aus; die Befehle stehen in docs/SICHERUNG.md.</p>
  </Hinweis>
)
