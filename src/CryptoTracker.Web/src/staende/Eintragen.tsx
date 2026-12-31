import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query'
import { ImageUp } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { berechnetAbfrage, liesStandbilder, merkeStand } from '../api/abfragen.ts'
import type { Bildergebnis, Walletstaende } from '../api/typen.ts'
import { heute } from '../import/Zeitraumfelder.tsx'
import { CoinName, eingabefeld, Fehler, Hinweis, Karte, Knopf, Laedt, Zahlenfeld } from '../ui/Bausteine.tsx'
import { cx } from '../ui/cx.ts'
import { anzahl, datum, menge } from '../ui/format.ts'
import { ausBild, gesetzt, gleicherCoin, kuerzelAus, mengen, zeilen, type Eingabezeile } from './eingabe.ts'

export function Eintragen({ wallet: w, mitBildern, onFertig }: { wallet: Walletstaende; mitBildern: boolean; onFertig: () => void }) {
  const [tag, setTag] = useState(heute)
  const [eingaben, setEingaben] = useState<Eingabezeile[]>([])
  const [notiz, setNotiz] = useState('')
  const [unlesbar, setUnlesbar] = useState(false)
  const berechnet = useQuery({ ...berechnetAbfrage(w.wallet, tag), enabled: tag !== '', placeholderData: keepPreviousData })
  const speichern = useMutation({ mutationFn: () => merkeStand(w.wallet, tag, mengen(eingaben), notiz), onSuccess: onFertig })
  const alle = zeilen(berechnet.data ?? [], eingaben)
  const nachgesehen = mengen(eingaben).length

  return (
    <form
      className="grid grid-cols-1 gap-5"
      onSubmit={(e) => {
        e.preventDefault()
        // Sonst fiele ein vertippter Betrag still heraus und der Coin gälte als nicht nachgesehen.
        const falsch = e.currentTarget.querySelector<HTMLInputElement>('input[aria-invalid=true]')
        setUnlesbar(falsch !== null)
        if (falsch) falsch.focus()
        else speichern.mutate()
      }}
    >
      <h2>Stand eintragen</h2>
      <label className="grid gap-1 text-sm text-ink-muted sm:max-w-52">
        Tag, an dem du nachgesehen hast
        <input type="date" required max={heute()} value={tag} onChange={(e) => setTag(e.target.value)} className={eingabefeld} />
      </label>
      {mitBildern ? <Bilder onGelesen={(b) => { setEingaben((alt) => ausBild(alt, b.coins)); if (b.tag) setTag(b.tag) }} /> : null}

      <Karte className="overflow-hidden">
        <div className="border-b border-line px-4 py-3 sm:px-5">
          <h3>Wie viel ist wirklich da?</h3>
          <p className="text-[0.9375rem] text-ink-muted">Was du nicht nachgesehen hast, lässt du leer. Ist ein Coin gar nicht mehr da, trag 0 ein.</p>
        </div>
        {berechnet.isError ? <div className="p-4"><Fehler fehler={berechnet.error} /></div> : berechnet.isPending && tag !== '' ? <Laedt /> : (
          <ul>
            {alle.map((z) => {
              const soll = berechnet.data?.find((b) => b.symbol === z.symbol)?.menge ?? 0
              return (
                <li key={z.symbol} className="grid grid-cols-[1fr_minmax(0,11rem)] items-center gap-x-4 border-b border-line px-4 py-2.5 last:border-b-0 sm:grid-cols-[1fr_minmax(0,15rem)] sm:px-5">
                  <span className="min-w-0">
                    <CoinName symbol={z.symbol} className="font-medium" />
                    <span className="block text-sm text-ink-muted tabular-nums">Laut Anwendung {menge(soll)}</span>
                    {z.unsicher ? <span className="block text-sm font-medium text-warning">Nicht eindeutig, bitte genau prüfen</span> : null}
                  </span>
                  <Zahlenfeld aria-label={`Wirklicher Stand ${z.symbol}`} wert={z.echt} onWert={(echt) => setEingaben((alt) => gesetzt(alt, { symbol: z.symbol, echt, unsicher: false }))} />
                </li>
              )
            })}
          </ul>
        )}
        <NeuerCoin vorhanden={alle.map((z) => z.symbol)} onNeu={(symbol) => setEingaben((alt) => gesetzt(alt, { symbol, echt: null, unsicher: false }))} />
      </Karte>

      <label className="grid gap-1 text-sm text-ink-muted">
        Notiz (wenn du magst)
        <textarea rows={2} maxLength={500} value={notiz} onChange={(e) => setNotiz(e.target.value)} placeholder="zum Beispiel: vermutlich Airdrop" className={cx(eingabefeld, 'py-2')} />
      </label>
      {unlesbar ? <Fehler fehler={new Error('Eine Menge ist nicht zu lesen. Bitte zum Beispiel 1.234,567 schreiben.')} /> : null}
      {speichern.isError ? <Fehler fehler={speichern.error} /> : null}
      <div className="sticky bottom-0 -mx-4 flex flex-wrap items-center gap-3 bg-canvas px-4 py-3">
        <Knopf type="submit" art="haupt" disabled={nachgesehen === 0 || speichern.isPending}>
          {speichern.isPending ? 'Wird gespeichert …' : nachgesehen === 0 ? 'Stand speichern' : `${anzahl(nachgesehen, 'Coin', 'Coins')} speichern`}
        </Knopf>
        <Knopf disabled={speichern.isPending} onClick={onFertig}>Abbrechen</Knopf>
      </div>
    </form>
  )
}

function NeuerCoin({ vorhanden, onNeu }: { vorhanden: string[]; onNeu: (symbol: string) => void }) {
  const [text, setText] = useState('')
  const symbol = kuerzelAus(text)
  const doppelt = symbol !== null && vorhanden.some((v) => gleicherCoin(v, symbol))
  const nimm = () => { if (symbol && !doppelt) { onNeu(symbol); setText('') } }
  return (
    <div className="border-t border-line px-4 py-3 sm:px-5">
      <div className="flex items-end gap-3">
        <label className="grid min-w-0 gap-1 text-sm text-ink-muted">
          Weiterer Coin
          <input type="text" autoComplete="off" maxLength={15} placeholder="z. B. DOT" value={text} onChange={(e) => setText(e.target.value)} className={cx(eingabefeld, 'max-w-36 uppercase placeholder:normal-case')}
            onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); nimm() } }} />
        </label>
        <Knopf disabled={symbol === null || doppelt} onClick={nimm}>Hinzufügen</Knopf>
      </div>
      {doppelt ? <p className="mt-1 text-sm text-ink-muted">{symbol} steht schon in der Liste.</p> : null}
    </div>
  )
}

/** Wählen, hereinziehen oder mit Strg+V einfügen. Die Bilder bleiben daneben stehen, damit man vergleichen kann. */
function Bilder({ onGelesen }: { onGelesen: (b: Bildergebnis) => void }) {
  const feld = useRef<HTMLInputElement>(null)
  const [drueber, setDrueber] = useState(false)
  const [bilder, setBilder] = useState<string[]>([])
  const lesen = useMutation({ mutationFn: liesStandbilder, onSuccess: onGelesen })
  const { mutate, isPending } = lesen

  const nimm = (dateien: FileList | null | undefined) => {
    const liste = [...(dateien ?? [])]
    if (feld.current) feld.current.value = ''
    if (liste.length === 0 || isPending) return
    setBilder(liste.filter((d) => d.type.startsWith('image/')).map((d) => URL.createObjectURL(d)))
    mutate(liste)
  }
  useEffect(() => () => bilder.forEach((b) => URL.revokeObjectURL(b)), [bilder])
  useEffect(() => {
    const einfuegen = (e: ClipboardEvent) => {
      if (!e.clipboardData?.files.length) return
      e.preventDefault()
      nimm(e.clipboardData.files)
    }
    window.addEventListener('paste', einfuegen)
    return () => window.removeEventListener('paste', einfuegen)
  })

  return (
    <div className="grid grid-cols-1 gap-3">
      <div
        onDragOver={(e) => { e.preventDefault(); setDrueber(true) }} onDragLeave={() => setDrueber(false)}
        onDrop={(e) => { e.preventDefault(); setDrueber(false); nimm(e.dataTransfer.files) }}
        className={cx('grid justify-items-center gap-3 rounded-card border-2 border-dashed px-4 py-6 text-center', drueber ? 'border-accent bg-accent-soft' : 'border-line-strong bg-surface')}
      >
        <ImageUp aria-hidden="true" className="size-8 text-ink-faint" />
        <p>Statt zu tippen: Screenshot der Börse oder vom Ledger auslesen</p>
        <Knopf disabled={isPending} onClick={() => feld.current?.click()}>{isPending ? 'Wird ausgelesen …' : 'Screenshot wählen'}</Knopf>
        <input ref={feld} type="file" multiple accept="image/png,image/jpeg,image/webp" className="sr-only" tabIndex={-1} aria-label="Screenshot wählen" onChange={(e) => nimm(e.target.files)} />
        <p className="text-sm text-ink-muted"><span className="max-sm:hidden">Du kannst ihn auch hierher ziehen oder mit Strg+V einfügen. </span>Zum Auslesen geht das Bild an das Sprachmodell in Azure. Gespeichert wird es nicht.</p>
      </div>
      {lesen.isError ? <Fehler fehler={lesen.error} /> : null}
      {lesen.isSuccess ? (
        <div role="status">
          <Hinweis>
            {anzahl(lesen.data.coins.length, 'Coin', 'Coins')} erkannt und unten eingetragen{lesen.data.tag ? `, Datum vom Bild: ${datum(lesen.data.tag)}` : ''}. Bitte jede Menge mit dem Bild vergleichen, bevor du speicherst.
          </Hinweis>
        </div>
      ) : null}
      {bilder.length > 0 ? (
        <ul className="grid gap-3 sm:grid-cols-2">
          {bilder.map((b, i) => <li key={b} className="max-h-96 overflow-auto rounded-card border border-line"><img src={b} alt={`Screenshot ${i + 1}`} className="w-full" /></li>)}
        </ul>
      ) : null}
    </div>
  )
}
