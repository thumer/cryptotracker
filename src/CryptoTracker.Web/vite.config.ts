import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Beim Entwickeln läuft die API getrennt: 5390 mit den eigenen Daten, 5391 mit den Beispieldaten.
const port = Number(process.env['CT_WEB_PORT'] ?? 5373)
const api = process.env['CT_API_URL'] ?? 'http://localhost:5390'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  // Die gebaute Oberfläche liefert die API selbst aus.
  build: { outDir: '../CryptoTracker.Api/wwwroot', emptyOutDir: true },
  server: { host: 'localhost', port, strictPort: true, proxy: { '/api': { target: api, changeOrigin: true } } },
})
