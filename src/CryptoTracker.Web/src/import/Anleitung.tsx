import { ChevronRight } from 'lucide-react'
import { Karte } from '../ui/Bausteine.tsx'

const quellen: { name: string; text: string }[] = [
  { name: 'Binance', text: 'Am einfachsten direkt abrufen. Als Datei gehen der Kontoauszug („Transaction History“) und die Listen für Handel, Convert, Ein- und Auszahlungen. Der Kontoauszug allein reicht meist, die einzelnen Listen sind genauer.' },
  { name: 'bitcoin.de', text: 'Neue Bewegungen am einfachsten direkt abrufen; weit zurück reicht das nicht. Als Datei den Kontoauszug als CSV, für jeden Coin einen eigenen. Die kurzen Listen der Käufe und Verkäufe enthalten keine Gebühren und gehen deshalb nicht.' },
  { name: 'Bitpanda', text: 'Am einfachsten direkt abrufen. Als Datei geht der Export aller Transaktionen als CSV aus dem Verlauf.' },
  { name: 'Ledger', text: 'In Ledger Live bei den Konten die Vorgänge als CSV exportieren. Bitte je Wallet nur dessen eigene Konten auswählen.' },
  { name: 'Alles andere', text: 'Eine eigene Tabelle mit den Spalten Datum, Typ (Eingang oder Ausgang), Coin, Amount und bei Bedarf Fee, TXID und Kommentar. Die Zeiten gelten als UTC.' },
]

export function AnleitungDateien() {
  return (
    <details className="group">
      <summary className="flex min-h-11 w-fit items-center gap-1.5 rounded-control font-medium text-ink-muted hover:text-ink">
        <ChevronRight aria-hidden="true" className="size-4 transition-transform group-open:rotate-90" />
        Woher bekomme ich die Dateien?
      </summary>
      <Karte className="mt-2 p-4 sm:p-5">
        <dl className="grid gap-3">
          {quellen.map((q) => <div key={q.name}><dt className="font-medium">{q.name}</dt><dd className="text-ink-muted">{q.text}</dd></div>)}
        </dl>
      </Karte>
    </details>
  )
}
