import type { Vorschauzeile, Zeilenzustand } from '../api/typen.ts'

export const nach = (zeilen: readonly Vorschauzeile[], zustand: Zeilenzustand) => zeilen.filter((z) => z.zustand === zustand)

/** Neues ist vorgewählt; was unsicher ist, wählt die Person selbst dazu. */
export const vorauswahl = (zeilen: readonly Vorschauzeile[]): ReadonlySet<number> => new Set(nach(zeilen, 'Neu').map((z) => z.nr))

export function umgeschaltet(auswahl: ReadonlySet<number>, nummern: readonly number[], an: boolean): ReadonlySet<number> {
  const neu = new Set(auswahl)
  for (const nr of nummern) if (an) neu.add(nr); else neu.delete(nr)
  return neu
}

/** Zusammen, was denselben Grund hat; das Häufigste zuerst. */
export function nachGrund(zeilen: readonly Vorschauzeile[]): [string, number][] {
  const gruende = new Map<string, number>()
  for (const z of zeilen) gruende.set(z.grund ?? '', (gruende.get(z.grund ?? '') ?? 0) + 1)
  return [...gruende].sort((a, b) => b[1] - a[1])
}
