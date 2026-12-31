import type { Zeitraum } from '../api/typen.ts'
import { eingabefeld } from '../ui/Bausteine.tsx'

export const heute = () => new Date().toLocaleDateString('sv-SE')

export const gueltig = (z: Zeitraum) => z.von !== '' && z.bis !== '' && z.von <= z.bis

/** Zwei Felder für „von“ und „bis“. */
export function Zeitraumfelder({ wert, onWert }: { wert: Zeitraum; onWert: (z: Zeitraum) => void }) {
  return (
    <div className="grid gap-3 sm:max-w-md sm:grid-cols-2">
      <label className="grid gap-1 text-sm text-ink-muted">
        Von
        <input type="date" required max={heute()} value={wert.von} onChange={(e) => onWert({ ...wert, von: e.target.value })} className={eingabefeld} />
      </label>
      <label className="grid gap-1 text-sm text-ink-muted">
        Bis
        <input type="date" required max={heute()} value={wert.bis} onChange={(e) => onWert({ ...wert, bis: e.target.value })} className={eingabefeld} />
      </label>
      {wert.von !== '' && wert.bis !== '' && wert.von > wert.bis ? <p role="alert" className="text-sm text-danger sm:col-span-2">Das Ende liegt vor dem Anfang.</p> : null}
    </div>
  )
}
