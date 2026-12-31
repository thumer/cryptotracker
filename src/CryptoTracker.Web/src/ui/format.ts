// Österreichische Schreibweise für alles, was eine Person liest: 1.234,56 € und 29.11.2026.
const betrag = new Intl.NumberFormat('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
const genau = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 8 })
const kurzGross = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 2 })
const kurzKlein = new Intl.NumberFormat('de-DE', { maximumSignificantDigits: 4 })
const zeitpunkt = new Intl.DateTimeFormat('de-AT', { dateStyle: 'medium', timeStyle: 'short' })
const utc = new Intl.DateTimeFormat('de-AT', { timeStyle: 'short', timeZone: 'UTC' })

const minus = (text: string) => text.replace('-', '−')

export const euro = (wert: number) => `${minus(betrag.format(wert))} €`

/** Alle Stellen, die der Coin hat. */
export const menge = (wert: number) => minus(genau.format(wert))

/** So viele Stellen, wie man zum Wiedererkennen braucht. */
export const mengeKurz = (wert: number) => minus((Math.abs(wert) >= 100 ? kurzGross : kurzKlein).format(wert))

/** Ein Kurs ist oft viel kleiner als ein Cent; dann zählen die ersten Stellen, die nicht null sind. */
export const kursZahl = (wert: number) => (Math.abs(wert) < 0.0001 ? mengeKurz(wert) : menge(Number(wert.toPrecision(8))))
export const kursEuro = (wert: number) => (wert !== 0 && Math.abs(wert) < 0.01 ? `${kursZahl(wert)} €` : euro(wert))

/** "2026-11-29" → "29.11.2026", ohne Umweg über eine Zeitzone. */
export function datum(tag: string): string {
  const [jahr, monat, t] = tag.slice(0, 10).split('-')
  return `${t}.${monat}.${jahr}`
}

export const datumUhrzeit = (zeit: string) => zeitpunkt.format(new Date(zeit))

/** Blockexplorer rechnen oft in UTC. */
export const uhrzeitUtc = (zeit: string) => utc.format(new Date(zeit))

export const zeitraum = (von: string, bis: string) => (von === bis ? datum(von) : `${datum(von)} – ${datum(bis)}`)

export const anzahl = (n: number, eins: string, viele: string) => `${n} ${n === 1 ? eins : viele}`
