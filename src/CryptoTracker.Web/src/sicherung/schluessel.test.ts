import assert from 'node:assert/strict'
import { createHash, createPrivateKey, createPublicKey } from 'node:crypto'
import { test } from 'node:test'
import { dateiname, erzeugeSchluesselpaar, kurzeKennung } from './schluessel.ts'

test('Der private Schlüssel gehört zum öffentlichen, und die Kennung ist die des Servers', async () => {
  const paar = await erzeugeSchluesselpaar()
  const spki = createPublicKey(paar.oeffentlich).export({ type: 'spki', format: 'der' })
  assert.deepEqual(createPublicKey(createPrivateKey(paar.privat)).export({ type: 'spki', format: 'der' }), spki)
  assert.equal(paar.kennung, createHash('sha256').update(spki).digest('hex'))
  assert.equal(createPrivateKey(paar.privat).asymmetricKeyDetails?.modulusLength, 4096)
})

test('Kennung und Dateiname sind kurz und eindeutig lesbar', () => {
  assert.equal(kurzeKennung('0123456789abcdef9999'), '0123 4567 89ab cdef')
  assert.equal(dateiname('0123456789abcdef'), 'cryptotracker-sicherung-01234567.privat.pem')
})
