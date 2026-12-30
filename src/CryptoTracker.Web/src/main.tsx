import { QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider } from '@tanstack/react-router'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { queryClient } from './api/abfragen.ts'
import { router } from './app/router.tsx'
import './index.css'

const wurzel = document.getElementById('root')
if (!wurzel) throw new Error('In index.html fehlt das Element #root.')

createRoot(wurzel).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>
  </StrictMode>,
)
