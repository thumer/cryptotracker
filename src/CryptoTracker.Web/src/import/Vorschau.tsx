import { useMutation } from '@tanstack/react-query'
import { ArrowRight, ChevronRight } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { merkeZeitraum, speichereImport } from '../api/abfragen.ts'
import type { Importergebnis, Importvorschau, Vorschauzeile, Zeitraum } from '../api/typen.ts'
import { CoinName, Fehler, Hinweis, Karte, Knopf } from '../ui/Bausteine.tsx'
import { anzahl, datumUhrzeit, menge } from '../ui/format.ts'
import { nach, nachGrund, umgeschaltet, vonBis, vorauswahl } from './zeilen.ts'
import { gueltig, Zeitraumfelder } from './Zeitraumfelder.tsx'

/** So viele Zeilen stehen gleich da; der Rest kommt auf Wunsch. */
const seite = 100

/** `zeitraum`: der abgefragte Zeitraum, wenn er bekannt ist; sonst schlagen die Zeilen einen vor. */
export function Vorschau({ vorschau, zeitraum, onFertig, onZurueck }: { vorschau: Importvorschau; zeitraum?: Zeitraum | null; onFertig: (e: Importergebnis) => void; onZurueck: () => void }) {
  const [auswahl, setAuswahl] = useState(() => vorauswahl(vorschau.zeilen))
  const [alles, setAlles] = useState(false)
  const [spanne, setSpanne] = useState<Zeitraum>(() => zeitraum ?? vonBis(vorschau.zeilen))
  const vollstaendig = alles ? spanne : null
  const speichern = useMutation({
    mutationFn: async (): Promise<Importergebnis> => {
      if (auswahl.size > 0 || vorschau.neueAdressen > 0) return speichereImport(vorschau.id, [...auswahl], vollstaendig)
      if (vollstaendig) await merkeZeitraum(vorschau.wallet, vollstaendig)
      return { id: '', gespeichert: 0, einzuordnen: 0, kurseFehlen: 0, adressen: 0 }
    },
    onSuccess: onFertig,
  })
  const [neu, pruefen, vorhanden, ausgelassen] = [nach(vorschau.zeilen, 'Neu'), nach(vorschau.zeilen, 'Pruefen'), nach(vorschau.zeilen, 'Vorhanden'), nach(vorschau.zeilen, 'Ausgelassen')]
  const schalte = (nummern: number[], an: boolean) => setAuswahl((a) => umgeschaltet(a, nummern, an))
  const nichts = neu.length + pruefen.length === 0

  return (
    <div className="grid grid-cols-1 gap-5">
      <h2>{nichts ? 'Nichts Neues' : `${anzahl(neu.length, 'neue Zeile', 'neue Zeilen')}${pruefen.length > 0 ? `, ${pruefen.length} zu prüfen` : ''}`}</h2>
      {nichts ? <p>Alles aus {vorschau.zeilen.length === 0 ? 'diesem Zeitraum' : 'diesen Listen'} ist schon da.</p> : null}
      {vorschau.neueAdressen > 0 ? <p>{anzahl(vorschau.neueAdressen, 'Überweisung, die es schon gibt, bekommt', 'Überweisungen, die es schon gibt, bekommen')} beim Speichern die Adresse, an die sie ging. Sonst ändert sich an ihnen nichts.</p> : null}
      {vorschau.hinweise.map((h) => <Hinweis key={h} art="warnung">{h}</Hinweis>)}
      {vorschau.sperre ? <Hinweis art="warnung">{vorschau.sperre}</Hinweis> : null}

      {pruefen.length > 0 ? (
        <Zeilen titel="Bitte ansehen" text="Hier ist nicht sicher, ob die Zeile neu ist. Hake an, was dazukommen soll." zeilen={pruefen} auswahl={auswahl} onSchalte={schalte} />
      ) : null}
      {neu.length > 0 ? <Zeilen titel="Neu" zeilen={neu} auswahl={auswahl} onSchalte={schalte} /> : null}
      {vorschau.bestand.length > 0 ? <Bestand vorschau={vorschau} /> : null}
      {vorhanden.length > 0 ? (
        <Zugeklappt titel={`${anzahl(vorhanden.length, 'Zeile ist', 'Zeilen sind')} schon da`}>
          <Liste zeilen={vorhanden} />
        </Zugeklappt>
      ) : null}
      {ausgelassen.length > 0 ? (
        <Zugeklappt titel={`${anzahl(ausgelassen.length, 'Zeile wird', 'Zeilen werden')} ausgelassen`}>
          <ul className="grid gap-1 px-4 py-3 sm:px-5">{nachGrund(ausgelassen).map(([grund, n]) => <li key={grund}><span className="tabular-nums">{n}</span> × {grund}</li>)}</ul>
        </Zugeklappt>
      ) : null}

      <Karte className="grid gap-3 px-4 py-3 sm:px-5">
        <label className="flex min-h-11 cursor-pointer items-center gap-3 font-medium">
          <input type="checkbox" className="size-4.5 shrink-0 accent-accent" checked={alles} onChange={(e) => setAlles(e.target.checked)} />
          Aus einem Zeitraum ist damit alles da
        </label>
        {alles ? (
          <>
            <Zeitraumfelder wert={spanne} onWert={setSpanne} />
            <p className="text-sm text-ink-muted">Gib den Zeitraum an, den du bei der Börse ausgewählt hast, auch wenn die Liste nur wenige Einträge hat.</p>
          </>
        ) : <p className="-mt-1 text-sm text-ink-muted">Dann siehst du unter „Was ist schon eingelesen?“, was noch fehlt.</p>}
      </Karte>

      {speichern.isError ? <Fehler fehler={speichern.error} /> : null}
      <div className="sticky bottom-0 -mx-4 flex flex-wrap gap-3 bg-canvas px-4 py-3">
        {nichts && !alles && vorschau.neueAdressen === 0 ? null : (
          <Knopf art="haupt" disabled={(auswahl.size === 0 && !alles && vorschau.neueAdressen === 0) || (alles && !gueltig(spanne)) || speichern.isPending} onClick={() => speichern.mutate()}>
            {speichern.isPending ? 'Wird gespeichert …' : auswahl.size === 0 ? (vorschau.neueAdressen > 0 ? 'Adressen ergänzen' : 'Zeitraum merken') : `${anzahl(auswahl.size, 'Zeile', 'Zeilen')} speichern`}
          </Knopf>
        )}
        <Knopf disabled={speichern.isPending} onClick={onZurueck}>{nichts && vorschau.neueAdressen === 0 ? 'Zurück' : 'Verwerfen'}</Knopf>
      </div>
    </div>
  )
}

function Zeilen({ titel, text, zeilen, auswahl, onSchalte }: {
  titel: string; text?: string; zeilen: Vorschauzeile[]; auswahl: ReadonlySet<number>; onSchalte: (nummern: number[], an: boolean) => void
}) {
  const gewaehlt = zeilen.filter((z) => auswahl.has(z.nr)).length
  return (
    <Karte className="overflow-hidden">
      <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-1 border-b border-line px-4 py-3 sm:px-5">
        <div>
          <h3>{titel}</h3>
          {text ? <p className="text-[0.9375rem] text-ink-muted">{text}</p> : null}
        </div>
        <Knopf groesse="klein" art="leise" onClick={() => onSchalte(zeilen.map((z) => z.nr), gewaehlt < zeilen.length)}>{gewaehlt < zeilen.length ? 'Alle anhaken' : 'Keine anhaken'}</Knopf>
      </div>
      <Liste zeilen={zeilen} auswahl={auswahl} onSchalte={(nr, an) => onSchalte([nr], an)} />
    </Karte>
  )
}

function Liste({ zeilen, auswahl, onSchalte }: { zeilen: Vorschauzeile[]; auswahl?: ReadonlySet<number>; onSchalte?: (nr: number, an: boolean) => void }) {
  const [sichtbar, setSichtbar] = useState(seite)
  return (
    <>
      <ul>
        {zeilen.slice(0, sichtbar).map((z) => {
          const inhalt = (
            <span className="grid min-w-0 flex-1 gap-x-4 sm:grid-cols-[10rem_1fr]">
              <span className="text-ink-muted tabular-nums">{datumUhrzeit(z.zeit)}</span>
              <span className="min-w-0">
                <Bewegung zeile={z} />
                {z.grund ? <span className="block text-[0.9375rem] text-ink-muted">{z.grund}</span> : null}
              </span>
            </span>
          )
          return (
            <li key={z.nr} className="border-b border-line last:border-b-0">
              {auswahl && onSchalte ? (
                <label className="flex min-h-11 cursor-pointer items-start gap-3 px-4 py-2.5 hover:bg-sunken sm:px-5">
                  <input type="checkbox" className="mt-1 size-4.5 shrink-0 accent-accent" checked={auswahl.has(z.nr)} onChange={(e) => onSchalte(z.nr, e.target.checked)} />
                  {inhalt}
                </label>
              ) : <div className="flex px-4 py-2 sm:px-5">{inhalt}</div>}
            </li>
          )
        })}
      </ul>
      {zeilen.length > sichtbar ? <div className="border-t border-line p-2 text-center"><Knopf art="leise" onClick={() => setSichtbar(zeilen.length)}>Alle {zeilen.length} zeigen</Knopf></div> : null}
    </>
  )
}

const Betrag = ({ wert, symbol }: { wert: number; symbol: string }) => (
  <span className="inline-flex items-center gap-1.5 whitespace-nowrap tabular-nums">{menge(wert)} <CoinName symbol={symbol} /></span>
)

function Bewegung({ zeile }: { zeile: Vorschauzeile }) {
  const { handel: h, bewegung: b } = zeile.fund
  if (h)
    return (
      <span className="flex flex-wrap items-center gap-x-2">
        <Betrag wert={h.vonMenge + h.vonGebuehr} symbol={h.vonSymbol} />
        <ArrowRight aria-label="wird zu" className="size-4 shrink-0 text-ink-faint" />
        <Betrag wert={h.nachMenge - h.nachGebuehr} symbol={h.nachSymbol} />
        {h.fremdSymbol ? <span className="text-ink-muted">Gebühr {menge(h.fremdGebuehr)} {h.fremdSymbol}</span> : null}
      </span>
    )
  if (!b) return null
  return (
    <span className="flex flex-wrap items-center gap-x-2">
      {b.eingang ? 'Eingang' : 'Ausgang'} <Betrag wert={b.menge} symbol={b.symbol} />
      {b.gebuehr > 0 ? <span className="text-ink-muted">davon Gebühr {menge(b.gebuehr)}</span> : null}
      {b.kommentar ? <span className="text-ink-muted">{b.kommentar}</span> : null}
    </span>
  )
}

function Bestand({ vorschau }: { vorschau: Importvorschau }) {
  const mitBoerse = vorschau.bestand.some((b) => b.lautBoerse !== null)
  const gleich = (a: number, b: number) => Math.abs(a - b) <= Math.max(1e-6, Math.abs(b) * 1e-6)
  return (
    <Karte className="overflow-x-auto">
      <div className="px-4 pt-3 sm:px-5">
        <h3>Bestand in diesem Wallet</h3>
        <p className="text-[0.9375rem] text-ink-muted">„Danach“ gilt, wenn alle neuen Zeilen gespeichert werden.</p>
      </div>
      <table className="mt-2 w-full text-right tabular-nums [&_td]:px-3 [&_td]:py-2 [&_th]:px-3 [&_th]:py-2 [&_th]:font-medium [&_td:first-child]:pl-4 [&_th:first-child]:pl-4 sm:[&_td:first-child]:pl-5 sm:[&_th:first-child]:pl-5">
        <thead>
          <tr className="border-b border-line text-sm text-ink-muted">
            <th scope="col" className="text-left">Coin</th><th scope="col">Vorher</th><th scope="col">Danach</th>{mitBoerse ? <th scope="col">Laut Börse</th> : null}
          </tr>
        </thead>
        <tbody>
          {vorschau.bestand.map((b) => (
            <tr key={b.symbol} className="border-b border-line last:border-b-0">
              <th scope="row" className="text-left"><CoinName symbol={b.symbol} /></th>
              <td>{menge(b.vorher)}</td>
              <td>{menge(b.nachher)}</td>
              {mitBoerse ? (
                <td className={b.lautBoerse !== null && !gleich(b.nachher, b.lautBoerse) ? 'font-semibold text-warning' : ''}>
                  {b.lautBoerse === null ? '' : menge(b.lautBoerse)}
                  {b.lautBoerse !== null && !gleich(b.nachher, b.lautBoerse) ? <span className="block text-sm font-normal">weicht ab</span> : null}
                </td>
              ) : null}
            </tr>
          ))}
        </tbody>
      </table>
    </Karte>
  )
}

function Zugeklappt({ titel, children }: { titel: string; children: ReactNode }) {
  return (
    <details className="group">
      <summary className="flex min-h-11 w-fit items-center gap-1.5 rounded-control font-medium text-ink-muted hover:text-ink">
        <ChevronRight aria-hidden="true" className="size-4 transition-transform group-open:rotate-90" />
        {titel}
      </summary>
      <Karte className="mt-2 overflow-hidden">{children}</Karte>
    </details>
  )
}
