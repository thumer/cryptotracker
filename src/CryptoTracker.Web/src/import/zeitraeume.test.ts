import assert from 'node:assert/strict'
import { test } from 'node:test'
import { achse, lage, monatsende } from './zeitraeume.ts'

test('Die Achse reicht über ganze Jahre', () => {
  assert.deepEqual(achse({ beginn: '2024-06-12', heute: '2026-02-01' }), { von: '2024-01-01', bis: '2026-12-31', jahre: [2024, 2025, 2026] })
  assert.deepEqual(achse({ beginn: null, heute: '2026-02-01' }).jahre, [2026])
})

test('Ein ganzes Jahr füllt seinen Teil der Achse, auch im Schaltjahr', () => {
  const bogen = { von: '2024-01-01', bis: '2025-12-31' }
  assert.deepEqual(lage(bogen, bogen), { left: 0, width: 100 })
  const zweites = lage({ von: '2025-01-01', bis: '2025-12-31' }, bogen)
  assert.ok(Math.abs(zweites.left - (366 / 731) * 100) < 1e-9)
  assert.ok(Math.abs(zweites.left + zweites.width - 100) < 1e-9)
})

test('Der letzte Tag eines Monats stimmt', () => {
  assert.equal(monatsende('2024-02-01'), '2024-02-29')
  assert.equal(monatsende('2025-12-01'), '2025-12-31')
})
