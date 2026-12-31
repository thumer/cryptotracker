import type { Flussbild, Station } from '../api/typen.ts'

// Rechnet, wo jeder Kasten und jeder Faden steht. Kennt weder React noch den Browser.

export interface Kasten {
  station: Station
  x: number
  y: number
  hoehe: number
}

/** Ein Stück eines Fadens zwischen zwei Kästen; `ueber` sind Zwischenpunkte, wo er an einer Spalte vorbeiläuft. */
export interface Stueck {
  faden: number
  schritt: number
  vonSymbol: string
  nachSymbol: string
  dicke: number
  punkte: { x: number; y: number }[]
}

export interface Anordnung {
  breite: number
  hoehe: number
  kaesten: Kasten[]
  stuecke: Stueck[]
}

export const kastenbreite = 172
const abstandUnten = 18
const kleinsterAbstand = 64
/** Enger wird es nur, wenn dafür das ganze Bild ohne Schieben Platz hat. */
const engsterAbstand = 40
const fadenhoehe = 150
const duennsterFaden = 2

/** Ein Platz in einer Spalte: ein Kasten oder nur Raum für Fäden, die vorbeilaufen. */
interface Knoten {
  id: string
  spalte: number
  station?: Station
  faeden: number[]
  hoehe: number
  y: number
}

export function ordneAn(bild: Flussbild, verfuegbar: number, kastenhoehe: (station: Station) => number): Anordnung {
  if (bild.stationen.length === 0) return { breite: 0, hoehe: 0, kaesten: [], stuecke: [] }

  const summe = bild.faeden.reduce((s, f) => s + f.einstand, 0)
  const dicken = bild.faeden.map((f) => (summe > 0 ? Math.max(duennsterFaden, (f.einstand / summe) * fadenhoehe) : 6))
  const dickeVon = (faeden: number[]) => faeden.reduce((s, i) => s + dicken[i]!, 0)

  const knoten = new Map<string, Knoten>()
  for (const s of bild.stationen) knoten.set(s.id, { id: s.id, spalte: s.spalte, station: s, faeden: [], hoehe: 0, y: 0 })

  // Der Weg jedes Fadens durch alle Spalten. Überspringt er eine, bekommt er dort eigenen Raum und läuft nicht hinter einem Kasten durch.
  const wege = bild.faeden.map((faden, i) => {
    const weg: { knoten: Knoten; schritt: number }[] = []
    faden.schritte.forEach((schritt, n) => {
      const ziel = knoten.get(schritt.stationId)!
      const vorher = weg.at(-1)?.knoten
      if (vorher)
        for (let spalte = vorher.spalte + 1; spalte < ziel.spalte; spalte++) {
          const id = `${vorher.station?.id ?? vorher.id}>${ziel.id}@${spalte}`
          const raum = knoten.get(id) ?? { id, spalte, faeden: [], hoehe: 0, y: 0 }
          knoten.set(id, raum)
          raum.faeden.push(i)
          weg.push({ knoten: raum, schritt: n - 1 })
        }
      ziel.faeden.push(i)
      weg.push({ knoten: ziel, schritt: n })
    })
    return weg
  })

  for (const k of knoten.values()) k.hoehe = k.station ? Math.max(kastenhoehe(k.station), dickeVon(k.faeden) + 16) : dickeVon(k.faeden)

  const spaltenzahl = Math.max(...bild.stationen.map((s) => s.spalte)) + 1
  const spalten = Array.from({ length: spaltenzahl }, (_, i) => [...knoten.values()].filter((k) => k.spalte === i))
  const nachbarn = new Map<Knoten, { links: Knoten[]; rechts: Knoten[] }>([...knoten.values()].map((k) => [k, { links: [], rechts: [] }]))
  for (const weg of wege)
    weg.slice(1).forEach((s, i) => {
      nachbarn.get(s.knoten)!.links.push(weg[i]!.knoten)
      nachbarn.get(weg[i]!.knoten)!.rechts.push(s.knoten)
    })

  const mitte = (k: Knoten) => k.y + k.hoehe / 2
  const mittel = (liste: Knoten[], sonst: number) => (liste.length ? liste.reduce((s, k) => s + mitte(k), 0) / liste.length : sonst)

  for (const spalte of spalten) stapeln(spalte)
  // Mehrmals hin und her: Jeder Kasten rückt auf die Höhe dessen, womit er verbunden ist.
  for (let runde = 0; runde < 12; runde++) {
    const nachRechts = runde % 2 === 0
    for (const spalte of nachRechts ? spalten : [...spalten].reverse()) {
      const wunsch = new Map(spalte.map((k) => [k, mittel(nachbarn.get(k)![nachRechts ? 'links' : 'rechts'], mitte(k))]))
      spalte.sort((a, b) => wunsch.get(a)! - wunsch.get(b)!)
      setze(spalte, wunsch)
    }
  }

  const oben = Math.min(...[...knoten.values()].map((k) => k.y))
  for (const k of knoten.values()) k.y -= oben

  const platz = spaltenzahl > 1 ? (verfuegbar - spaltenzahl * kastenbreite) / (spaltenzahl - 1) : 0
  const abstand = spaltenzahl > 1 ? (platz >= engsterAbstand ? Math.min(220, platz) : kleinsterAbstand) : 0
  const xVon = (spalte: number) => spalte * (kastenbreite + abstand)

  // Wo ein Faden in einen Kasten eintritt, richtet sich nach der Höhe, aus der er kommt; so kreuzen sich möglichst wenige.
  const andocken = (seite: 'links' | 'rechts') => {
    const y = new Map<string, number>()
    for (const k of knoten.values()) {
      const beteiligt = k.faeden
        .map((i) => {
          const stelle = wege[i]!.findIndex((s) => s.knoten === k)
          return { i, nachbar: wege[i]![stelle + (seite === 'links' ? -1 : 1)]?.knoten }
        })
        .filter((b) => b.nachbar !== undefined)
        .sort((a, b) => mitte(a.nachbar!) - mitte(b.nachbar!) || a.i - b.i)
      let ab = mitte(k) - dickeVon(beteiligt.map((b) => b.i)) / 2
      for (const { i } of beteiligt) {
        y.set(`${k.id}|${i}`, ab + dicken[i]! / 2)
        ab += dicken[i]!
      }
    }
    return y
  }
  const [links, rechts] = [andocken('links'), andocken('rechts')]

  const stuecke: Stueck[] = []
  wege.forEach((weg, i) => {
    const schritte = bild.faeden[i]!.schritte
    let punkte: Stueck['punkte'] = []
    for (const { knoten: k, schritt } of weg) {
      const x = xVon(k.spalte)
      const hinein = links.get(`${k.id}|${i}`)
      if (hinein !== undefined) punkte.push({ x, y: hinein })
      if (k.station && punkte.length > 1) {
        stuecke.push({ faden: i, schritt: schritt - 1, vonSymbol: schritte[schritt - 1]!.symbol, nachSymbol: schritte[schritt]!.symbol, dicke: dicken[i]!, punkte })
      }
      if (k.station) punkte = []
      const hinaus = rechts.get(`${k.id}|${i}`)
      if (hinaus !== undefined) punkte.push({ x: x + kastenbreite, y: hinaus })
    }
  })

  return {
    breite: spaltenzahl * kastenbreite + (spaltenzahl - 1) * abstand,
    hoehe: Math.max(...[...knoten.values()].map((k) => k.y + k.hoehe)),
    kaesten: [...knoten.values()].filter((k) => k.station).map((k) => ({ station: k.station!, x: xVon(k.spalte), y: k.y, hoehe: k.hoehe })),
    stuecke,
  }
}

function stapeln(spalte: Knoten[]) {
  const gesamt = spalte.reduce((s, k) => s + k.hoehe + abstandUnten, -abstandUnten)
  let y = -gesamt / 2
  for (const k of spalte) {
    k.y = y
    y += k.hoehe + abstandUnten
  }
}

/** Setzt jeden Platz möglichst auf seine Wunschhöhe. Wo sich Plätze berühren, rücken sie gemeinsam, sodass sich der Fehler ausgleicht. */
function setze(spalte: Knoten[], wunsch: Map<Knoten, number>) {
  interface Block {
    knoten: Knoten[]
    y: number
    hoehe: number
  }
  const bloecke: Block[] = []
  for (const k of spalte) {
    let block: Block = { knoten: [k], y: wunsch.get(k)! - k.hoehe / 2, hoehe: k.hoehe }
    for (let davor = bloecke.at(-1); davor && davor.y + davor.hoehe + abstandUnten > block.y; davor = bloecke.at(-1)) {
      bloecke.pop()
      const alle = [...davor.knoten, ...block.knoten]
      let versatz = 0
      let fehler = 0
      for (const n of alle) {
        fehler += wunsch.get(n)! - n.hoehe / 2 - versatz
        versatz += n.hoehe + abstandUnten
      }
      block = { knoten: alle, y: fehler / alle.length, hoehe: versatz - abstandUnten }
    }
    bloecke.push(block)
  }
  for (const block of bloecke) {
    let y = block.y
    for (const k of block.knoten) {
      k.y = y
      y += k.hoehe + abstandUnten
    }
  }
}

/** Umriss eines Fadens: oben hin, unten zurück, überall gleich hoch und an jedem Kasten waagrecht. */
export function band(punkte: { x: number; y: number }[], dicke: number): string {
  const seite = (reihe: { x: number; y: number }[], versatz: number, beginn: string) =>
    reihe
      .map((p, i) => {
        const y = (p.y + versatz).toFixed(1)
        if (i === 0) return `${beginn}${p.x.toFixed(1)},${y}`
        const vor = reihe[i - 1]!
        const mitte = ((vor.x + p.x) / 2).toFixed(1)
        return `C${mitte},${(vor.y + versatz).toFixed(1)} ${mitte},${y} ${p.x.toFixed(1)},${y}`
      })
      .join('')
  return `${seite(punkte, -dicke / 2, 'M')}${seite([...punkte].reverse(), dicke / 2, 'L')}Z`
}

const winzig = 0.005

/**
 * Lässt Wege weg, die weder an Euro noch an Coins ein halbes Prozent ausmachen; sonst füllt ein Rest von ein paar Cent
 * das halbe Bild. Die Zahlen in den Kästen bleiben vollständig, und die Oberfläche nennt, was fehlt.
 */
export function ohneWinzige(bild: Flussbild): { bild: Flussbild; weggelassen: number; einstand: number } {
  const euro = bild.faeden.reduce((s, f) => s + f.einstand, 0)
  const ziel = (f: Flussbild['faeden'][number]) => f.schritte.at(-1)!.menge
  // Mengen verschiedener Coins lassen sich nicht vergleichen; dann zählen nur die Euro.
  const einCoin = new Set(bild.faeden.map((f) => f.schritte.at(-1)!.symbol)).size === 1
  const coins = bild.faeden.reduce((s, f) => s + ziel(f), 0)
  const faeden = bild.faeden.filter((f) => f.einstand >= euro * winzig && euro > 0 ? true : (einCoin || euro === 0) && ziel(f) >= coins * winzig)
  if (faeden.length === 0 || faeden.length === bild.faeden.length) return { bild, weggelassen: 0, einstand: 0 }
  const benutzt = new Set(faeden.flatMap((f) => f.schritte.map((s) => s.stationId)))
  const stationen = bild.stationen.filter((s) => benutzt.has(s.id))
  // Auch in der Mitte kann eine Spalte leer geworden sein.
  const spalten = [...new Set(stationen.map((s) => s.spalte))].sort((a, b) => a - b)
  return {
    bild: { stationen: stationen.map((s) => ({ ...s, spalte: spalten.indexOf(s.spalte) })), faeden },
    weggelassen: bild.faeden.length - faeden.length,
    einstand: euro - faeden.reduce((s, f) => s + f.einstand, 0),
  }
}
