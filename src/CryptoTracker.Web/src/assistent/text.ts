export const beispielfragen = [
  'Was fällt dir in den Daten auf?',
  'Was fehlt noch zum Einlesen?',
  'Muss ich für das letzte Jahr etwas erklären?',
  'Was darf ich steuerfrei verkaufen?',
  'Welche Möglichkeiten habe ich, wenn ich Verluste habe?',
] as const

/** Zerlegt eine Antwort in Text und Verweise auf Vorgänge wie [X34]. */
export function teile(text: string): { text: string; vorgang?: string }[] {
  const ergebnis: { text: string; vorgang?: string }[] = []
  let ab = 0
  for (const t of text.matchAll(/\[([HX]\d{1,9}(?::g)?)\]/g)) {
    if (t.index > ab) ergebnis.push({ text: text.slice(ab, t.index) })
    ergebnis.push({ text: t[1]!, vorgang: t[1]! })
    ab = t.index + t[0].length
  }
  if (ab < text.length) ergebnis.push({ text: text.slice(ab) })
  return ergebnis
}
