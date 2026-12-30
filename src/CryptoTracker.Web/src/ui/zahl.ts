/**
 * Was eine Person eintippt oder aus einer Börse einfügt: „1.234,5“, „0,5“ und auch „0.5“.
 * Ein einzelner Punkt vor genau drei Stellen trennt Tausender, außer davor steht null.
 */
export function zahlAus(text: string): number | null {
  const t = text.replace(/[\s€]/g, '')
  if (!/^\d[\d.,]*$|^,\d+$/.test(t)) return null
  let roh: string
  if (t.includes(',')) roh = t.replaceAll('.', '').replace(',', '.')
  else if (/^\d+\.\d+$/.test(t) && !/^[1-9]\d{0,2}\.\d{3}$/.test(t)) roh = t
  else if (/^\d{1,3}(\.\d{3})*$/.test(t) || /^\d+$/.test(t)) roh = t.replaceAll('.', '')
  else return null
  const wert = Number(roh)
  return Number.isFinite(wert) ? wert : null
}
