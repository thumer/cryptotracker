import { QueryClientProvider } from '@tanstack/react-query'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { queryClient } from './api/abfragen.ts'
import { App } from './app/App.tsx'
import { SessionProvider } from './konto/auth/session.tsx'
import './index.css'

const wurzel = document.getElementById('root')
if (!wurzel) throw new Error('In index.html fehlt das Element #root.')

createRoot(wurzel).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <SessionProvider>
        <App />
      </SessionProvider>
    </QueryClientProvider>
  </StrictMode>,
)
