import { useEffect, useState } from 'react'

/** Der Wert, sobald er sich kurz nicht mehr geändert hat; so wird nicht bei jedem Tastendruck gerechnet. */
export function useVerzoegert<T>(wert: T, ms = 250): T {
  const [ruhig, setRuhig] = useState(wert)
  useEffect(() => {
    const uhr = setTimeout(() => setRuhig(wert), ms)
    return () => clearTimeout(uhr)
  }, [wert, ms])
  return ruhig
}
