/**
 * Der Schlüssel entsteht hier im Browser. Sein privater Teil geht direkt in eine Datei auf diesem Gerät;
 * die Anwendung bekommt nur den öffentlichen.
 */
export interface Schluesselpaar {
  oeffentlich: string
  privat: string
  /** SHA-256 des öffentlichen Schlüssels; sie steht auch in jeder Sicherung. */
  kennung: string
}

export async function erzeugeSchluesselpaar(): Promise<Schluesselpaar> {
  const paar = await crypto.subtle.generateKey(
    { name: 'RSA-OAEP', modulusLength: 4096, publicExponent: new Uint8Array([1, 0, 1]), hash: 'SHA-256' }, true, ['encrypt', 'decrypt'],
  )
  const oeffentlich = await crypto.subtle.exportKey('spki', paar.publicKey)
  const summe = new Uint8Array(await crypto.subtle.digest('SHA-256', oeffentlich))
  return {
    oeffentlich: pem('PUBLIC KEY', oeffentlich),
    privat: pem('PRIVATE KEY', await crypto.subtle.exportKey('pkcs8', paar.privateKey)),
    kennung: Array.from(summe, (b) => b.toString(16).padStart(2, '0')).join(''),
  }
}

function pem(art: string, der: ArrayBuffer): string {
  const text = btoa(Array.from(new Uint8Array(der), (b) => String.fromCharCode(b)).join(''))
  return `-----BEGIN ${art}-----\n${(text.match(/.{1,64}/g) ?? []).join('\n')}\n-----END ${art}-----\n`
}

/** Die ersten 16 Zeichen in Vierergruppen, zum Vergleichen mit freiem Auge. */
export const kurzeKennung = (kennung: string) => (kennung.slice(0, 16).match(/.{1,4}/g) ?? []).join(' ')

export const dateiname = (kennung: string) => `cryptotracker-sicherung-${kennung.slice(0, 8)}.privat.pem`

/** Bietet eine Datei zum Speichern an; dabei verlässt nichts das Gerät. */
export function speichereDatei(name: string, inhalt: Blob) {
  const adresse = URL.createObjectURL(inhalt)
  const link = document.createElement('a')
  link.href = adresse
  link.download = name
  document.body.append(link)
  link.click()
  link.remove()
  // Bis dahin hat das Speichern begonnen; danach soll der Inhalt unter keiner Adresse mehr stehen.
  setTimeout(() => URL.revokeObjectURL(adresse), 10_000)
}
