import { useMutation, useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { useState } from 'react'
import { importAbfrage, ordneEin } from '../api/abfragen.ts'
import type { Vorgangszeile } from '../api/typen.ts'
import { Auswahl, Fehler, Karte, Knopf } from '../ui/Bausteine.tsx'

/** Von der anderen Seite gibt es keine Liste: Ihr Wallet ist nur genannt und lässt sich ändern, oder es fehlt noch ganz. */
export function Gegenwallet({ vorgang, genannt: { wallet, ziel, gegenueber } }: { vorgang: Vorgangszeile; genannt: NonNullable<Vorgangszeile['gegenwallet']> }) {
  const [offen, setOffen] = useState(false)
  const [wahl, setWahl] = useState(wallet ?? '')
  const daten = useQuery({ ...importAbfrage, enabled: offen })
  const speichern = useMutation({ mutationFn: () => ordneEin(vorgang.id, { gegenwallet: wahl }), onSuccess: () => setOffen(false) })
  const name = ziel ? vorgang.nachWalletname : vorgang.walletname
  return (
    <Karte className="grid max-w-3xl gap-3 p-4 sm:p-5">
      {wallet === null
        ? <p>Diese Coins gelten als weg. Gingen sie doch an ein eigenes Wallet, kannst du sie damit verbinden.</p>
        : <p>{ziel ? 'Wohin das ging' : 'Woher das kam'}, steht in keiner Liste. Festgelegt ist: <strong>{name}</strong>.</p>}
      {offen ? (
        <form className="grid gap-3 sm:flex sm:flex-wrap sm:items-end" onSubmit={(e) => { e.preventDefault(); speichern.mutate() }}>
          <div className="min-w-0 sm:w-80">
            <Auswahl titel={ziel ? 'Wohin ging das?' : 'Woher kam das?'} wert={wahl} onWahl={setWahl}
              wahl={[
                ...(wallet === null ? [{ wert: '', text: 'Bitte wählen' }] : []),
                ...(daten.data?.wallets ?? []).filter((w) => w.name !== gegenueber).map((w) => ({ wert: w.name, text: `${w.anzeige} (${w.person})` })),
              ]} />
          </div>
          <Knopf type="submit" art="haupt" disabled={!daten.data || wahl === (wallet ?? '') || speichern.isPending}>Speichern</Knopf>
          <Knopf onClick={() => { setOffen(false); setWahl(wallet ?? '') }}>Abbrechen</Knopf>
          <p className="w-full text-sm text-ink-muted">Fehlt das Wallet in der Liste, leg es unter <Link to="/importieren">Einlesen</Link> an.</p>
          {daten.isError ? <Fehler fehler={daten.error} /> : null}
          {speichern.isError ? <Fehler fehler={speichern.error} /> : null}
        </form>
      ) : <Knopf className="justify-self-start" onClick={() => setOffen(true)}>{wallet === null ? 'Mit eigenem Wallet verbinden' : 'Anderes Wallet wählen'}</Knopf>}
    </Karte>
  )
}
