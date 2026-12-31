import type { Postenwahl, Zuordnungsteil } from '../api/typen.ts'

/** Je Posten die Menge, die gehen soll. */
export type Auswahl = Readonly<Record<string, number>>

/** Dieselbe Grenze wie am Server: Darunter ist es ein Rechenrest und keine Menge. */
export const gleich = (a: number, b: number) => Math.abs(a - b) <= Math.max(1e-9, Math.abs(b) * 1e-12)

export const summe = (auswahl: Auswahl) => Object.values(auswahl).reduce((s, m) => s + m, 0)

/** Was noch zu verteilen ist; negativ, wenn zu viel verteilt ist. */
export function offen(auswahl: Auswahl, gesucht: number): number {
  const rest = gesucht - summe(auswahl)
  return gleich(rest, 0) || gleich(summe(auswahl), gesucht) ? 0 : rest
}

export const ausPosten = (posten: readonly Postenwahl[], welche: 'gewaehlt' | 'standard'): Auswahl =>
  Object.fromEntries(posten.filter((p) => p[welche] > 0).map((p) => [p.id, p[welche]]))

export const teile = (auswahl: Auswahl): Zuordnungsteil[] =>
  Object.entries(auswahl).filter(([, menge]) => menge > 0).map(([postenId, menge]) => ({ postenId, menge }))

/** Nimmt aus diesem Posten so viel, wie noch fehlt und da ist. */
export function fuelle(auswahl: Auswahl, posten: Postenwahl, gesucht: number): Auswahl {
  const andere = { ...auswahl, [posten.id]: 0 }
  return { ...andere, [posten.id]: Math.max(0, Math.min(posten.menge, offen(andere, gesucht))) }
}

/** Nimmt diese Posten so weit wie möglich und kürzt dafür die anderen, die zuletzt genannten zuerst. */
export function nurDiese(auswahl: Auswahl, posten: readonly Postenwahl[], alle: readonly Postenwahl[], gesucht: number): Auswahl {
  const neu: Record<string, number> = {}
  let rest = gesucht
  const nimm = (p: Postenwahl, hoechstens: number) => {
    const menge = gleich(rest, 0) ? 0 : Math.min(hoechstens, rest)
    if (menge > 0) neu[p.id] = menge
    rest -= menge
  }
  for (const p of posten) nimm(p, p.menge)
  for (const p of alle) if (!posten.includes(p)) nimm(p, auswahl[p.id] ?? 0)
  return neu
}

/** Posten derselben Börse, an der alles begann, die größte Menge zuerst. */
export function jeBoerse(posten: readonly Postenwahl[]): { name: string; menge: number; posten: Postenwahl[] }[] {
  const namen = [...new Set(posten.map((p) => p.herkunft.walletname))]
  return namen
    .map((name) => ({ name, posten: posten.filter((p) => p.herkunft.walletname === name) }))
    .map((g) => ({ ...g, menge: g.posten.reduce((s, p) => s + p.menge, 0) }))
    .sort((a, b) => b.menge - a.menge)
}

/** Aus diesen Posten geht schon alles, was gehen kann. */
export function ausgeschoepft(auswahl: Auswahl, posten: readonly Postenwahl[], gesucht: number): boolean {
  const gewaehlt = posten.reduce((s, p) => s + (auswahl[p.id] ?? 0), 0)
  const moeglich = Math.min(gesucht, posten.reduce((s, p) => s + p.menge, 0))
  return gewaehlt > 0 && (gewaehlt >= moeglich || gleich(gewaehlt, moeglich))
}

/** Ob zwei Auswahlen dieselben Coins meinen. */
export const dieselbe = (a: Auswahl, b: Auswahl) =>
  [...new Set([...Object.keys(a), ...Object.keys(b)])].every((id) => gleich(a[id] ?? 0, b[id] ?? 0))

/** Unter einem halben Prozent der Menge ist ein Posten ein Rest; er steht zugeklappt am Ende, solange nichts daraus geht. */
export function trenneReste(posten: readonly Postenwahl[], auswahl: Auswahl, gesucht: number): { sichtbar: Postenwahl[]; reste: Postenwahl[] } {
  const rest = (p: Postenwahl) => p.menge < gesucht * 0.005 && !((auswahl[p.id] ?? 0) > 0)
  const reste = posten.filter(rest)
  return reste.length < 3 ? { sichtbar: [...posten], reste: [] } : { sichtbar: posten.filter((p) => !rest(p)), reste }
}
