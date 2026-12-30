import { RouterProvider } from '@tanstack/react-router'
import { useSession } from '../konto/auth/session.tsx'
import { AuthCard } from '../konto/components/AuthCard.tsx'
import { ForgotPasswordPage } from '../konto/pages/ForgotPasswordPage.tsx'
import { LoginPage } from '../konto/pages/LoginPage.tsx'
import { SecondFactorSetupPage } from '../konto/pages/SecondFactorSetupPage.tsx'
import { SetPasswordPage } from '../konto/pages/SetPasswordPage.tsx'
import { paths, usePath } from '../konto/routing.ts'
import { Button } from '../konto/ui/Button.tsx'
import { Notice } from '../konto/ui/Feedback.tsx'
import { Laedt } from '../ui/Bausteine.tsx'
import { router } from './router.tsx'

/** Die Sitzung entscheidet, was es überhaupt gibt: ohne vollständige Anmeldung nur die Seiten rund um das Anmelden. */
export function App() {
  const pfad = usePath()
  const { session, retry } = useSession()

  // Der Link aus der E-Mail muss immer gehen, ob jemand angemeldet ist oder nicht.
  if (pfad === paths.setPassword) return <SetPasswordPage />

  switch (session.status) {
    case 'loading':
      return <main className="grid min-h-dvh place-items-center" aria-busy="true"><Laedt /></main>
    case 'unavailable':
      return (
        <AuthCard title="Nicht erreichbar">
          <Notice kind="error">{session.message}</Notice>
          <Button variant="primary" onClick={retry}>Erneut versuchen</Button>
        </AuthCard>
      )
    case 'signedOut':
      return pfad === paths.forgotPassword ? <ForgotPasswordPage /> : <LoginPage />
    case 'setupRequired':
      return <SecondFactorSetupPage user={session.user} />
    case 'signedIn':
      return <RouterProvider router={router} />
  }
}
