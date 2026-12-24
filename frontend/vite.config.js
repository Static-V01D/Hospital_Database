import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// https://vite.dev/config/
// /api is proxied to the ASP.NET backend (backend/Properties/launchSettings.json → http profile).
export default defineConfig({
  plugins: [react()],
  // The CSP in vercel.json does not allow data: fonts, so every asset is its own file.
  build: { assetsInlineLimit: 0 },
  server: {
    port: 5173,
    proxy: {
      '/api': { target: process.env.VITE_API_TARGET || 'http://localhost:5198', changeOrigin: true },
    },
  },
})
