import { queryOptions } from '@tanstack/react-query'
import { queryClient } from '../../api/abfragen.ts'
import { getSecondEmail } from './auth.ts'
import { listPasskeys } from './passkeys.ts'
import { listUsers } from './users.ts'

export { queryClient }

export const keys = {
  users: ['konto', 'users'] as const,
  passkeys: ['konto', 'passkeys'] as const,
  secondEmail: ['konto', 'second-email'] as const,
}

export const usersQuery = queryOptions({ queryKey: keys.users, queryFn: ({ signal }) => listUsers(signal) })
export const passkeysQuery = queryOptions({ queryKey: keys.passkeys, queryFn: ({ signal }) => listPasskeys(signal) })
export const secondEmailQuery = queryOptions({ queryKey: keys.secondEmail, queryFn: ({ signal }) => getSecondEmail(signal) })

/** German text for whatever went wrong while loading. */
export const errorText = (error: unknown, fallback = 'Das konnte nicht geladen werden.') => (error instanceof Error ? error.message : fallback)
