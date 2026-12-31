import { createRootRoute, createRoute, createRouter } from '@tanstack/react-router'
import type { Topf } from '../api/typen.ts'
import { AssistentSeite } from '../assistent/AssistentSeite.tsx'
import { BestandSeite } from '../bestand/BestandSeite.tsx'
import { FinanzamtSeite } from '../finanzamt/FinanzamtSeite.tsx'
import { JahrSeite } from '../finanzamt/JahrSeite.tsx'
import { BestandHerkunftSeite, VorgangSeite } from '../herkunft/HerkunftSeiten.tsx'
import { ImportSeite } from '../import/ImportSeite.tsx'
import { ZeitraeumeSeite } from '../import/ZeitraeumeSeite.tsx'
import { StaendeSeite } from '../staende/StaendeSeite.tsx'
import { AccountPage } from '../konto/pages/AccountPage.tsx'
import { UsersPage } from '../konto/pages/UsersPage.tsx'
import { KlaerungSeite } from '../klaerung/KlaerungSeite.tsx'
import { PlanenSeite } from '../planen/PlanenSeite.tsx'
import { filterarten, type Filterart } from '../vorgaenge/filter.ts'
import { VorgaengeSeite } from '../vorgaenge/VorgaengeSeite.tsx'
import { SicherungSeite } from '../sicherung/SicherungSeite.tsx'
import { ZuordnenSeite } from '../zuordnen/ZuordnenSeite.tsx'
import { WalletSeite } from '../herkunft/WalletSeite.tsx'
import { Rahmen } from './Rahmen.tsx'

const text = (wert: unknown) => (typeof wert === 'string' && wert !== '' ? wert : typeof wert === 'number' ? String(wert) : undefined)

export interface Vorgangssuche {
  waehlbar?: true
  blockchain?: true
  person?: string
  art?: Filterart
  coin?: string
  jahr?: string
  suche?: string
}

const wurzel = createRootRoute({ component: Rahmen, notFoundComponent: () => <p className="py-16 text-center">Diese Seite gibt es nicht.</p> })

const bestand = createRoute({
  getParentRoute: () => wurzel,
  path: '/',
  validateSearch: (suche: Record<string, unknown>): { person?: string; nach?: 'wallet' } => ({ person: text(suche['person']), nach: suche['nach'] === 'wallet' ? 'wallet' : undefined }),
  component: BestandSeite,
})

const herkunft = createRoute({
  getParentRoute: () => wurzel,
  path: '/herkunft',
  validateSearch: (suche: Record<string, unknown>): { wallet: string; symbol: string; topf?: Topf } => ({
    wallet: text(suche['wallet']) ?? '',
    symbol: text(suche['symbol']) ?? '',
    topf: suche['topf'] === 'Altbestand' || suche['topf'] === 'Neubestand' ? suche['topf'] : undefined,
  }),
  component: BestandHerkunftSeite,
})

const wallet = createRoute({
  getParentRoute: () => wurzel,
  path: '/wallet',
  validateSearch: (suche: Record<string, unknown>): { wallet: string; symbol?: string } => ({ wallet: text(suche['wallet']) ?? '', symbol: text(suche['symbol']) }),
  component: WalletSeite,
})

const vorgaenge = createRoute({
  getParentRoute: () => wurzel,
  path: '/vorgaenge',
  validateSearch: (suche: Record<string, unknown>): Vorgangssuche => ({
    person: text(suche['person']),
    art: filterarten.find((a) => a === suche['art']),
    coin: text(suche['coin']),
    jahr: text(suche['jahr']),
    suche: text(suche['suche']),
    waehlbar: suche['waehlbar'] === true || undefined,
    blockchain: suche['blockchain'] === true || undefined,
  }),
  component: VorgaengeSeite,
})

const vorgang = createRoute({ getParentRoute: () => wurzel, path: '/vorgaenge/$id', component: VorgangSeite })
const zuordnen = createRoute({ getParentRoute: () => wurzel, path: '/vorgaenge/$id/zuordnen', component: ZuordnenSeite })
const planen = createRoute({
  getParentRoute: () => wurzel,
  path: '/planen',
  validateSearch: (suche: Record<string, unknown>): { wallet?: string; symbol?: string } => ({ wallet: text(suche['wallet']), symbol: text(suche['symbol']) }),
  component: PlanenSeite,
})
const finanzamt = createRoute({
  getParentRoute: () => wurzel,
  path: '/finanzamt',
  validateSearch: (suche: Record<string, unknown>): { person?: string } => ({ person: text(suche['person']) }),
  component: FinanzamtSeite,
})
const jahr = createRoute({ getParentRoute: () => wurzel, path: '/finanzamt/$person/$jahr', component: JahrSeite })
const klaerung = createRoute({ getParentRoute: () => wurzel, path: '/zu-klaeren', component: KlaerungSeite })
const sicherung = createRoute({ getParentRoute: () => wurzel, path: '/sicherung', component: SicherungSeite })
const meinZugang = createRoute({ getParentRoute: () => wurzel, path: '/mein-zugang', component: AccountPage })
const zugaenge = createRoute({ getParentRoute: () => wurzel, path: '/zugaenge', component: UsersPage })
const importieren = createRoute({
  getParentRoute: () => wurzel,
  path: '/importieren',
  validateSearch: (suche: Record<string, unknown>): { wallet?: string } => ({ wallet: text(suche['wallet']) }),
  component: ImportSeite,
})

const zeitraeume = createRoute({
  getParentRoute: () => wurzel,
  path: '/zeitraeume',
  validateSearch: (suche: Record<string, unknown>): { person?: string } => ({ person: text(suche['person']) }),
  component: ZeitraeumeSeite,
})

const staende = createRoute({
  getParentRoute: () => wurzel,
  path: '/staende',
  validateSearch: (suche: Record<string, unknown>): { wallet?: string } => ({ wallet: text(suche['wallet']) }),
  component: StaendeSeite,
})

const assistent = createRoute({
  getParentRoute: () => wurzel,
  path: '/assistent',
  validateSearch: (suche: Record<string, unknown>): { gespraech?: string } => ({ gespraech: text(suche['gespraech']) }),
  component: AssistentSeite,
})

export const router = createRouter({ routeTree: wurzel.addChildren([bestand, herkunft, wallet, vorgaenge, vorgang, zuordnen, planen, finanzamt, jahr, klaerung, sicherung, importieren, zeitraeume, staende, assistent, meinZugang, zugaenge]), scrollRestoration: true })

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router
  }
}
