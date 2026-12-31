import assert from 'node:assert/strict'
import { test } from 'node:test'
import { teile } from './text.ts'

test('Verweise auf Vorgänge werden herausgelöst, alles andere bleibt Text', () => {
  assert.deepEqual(teile('Siehe [X34] und [H12:g].'), [{ text: 'Siehe ' }, { text: 'X34', vorgang: 'X34' }, { text: ' und ' }, { text: 'H12:g', vorgang: 'H12:g' }, { text: '.' }])
  assert.deepEqual(teile('Ohne [Verweis]'), [{ text: 'Ohne [Verweis]' }])
  assert.deepEqual(teile(''), [])
})
