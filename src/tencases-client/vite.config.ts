import { defineConfig, loadEnv } from 'vite'
import react from '@vitejs/plugin-react'

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd())

  return {
    plugins: [react()],

    // In production, VITE_API_BASE_URL can be set to the API server URL
    // e.g. VITE_API_BASE_URL=https://api.your-domain.com
    // Leave blank to serve API from the same origin (recommended when the .NET app
    // serves the React build as static files)
    ...(env.VITE_API_BASE_URL
      ? {}  // no proxy needed — requests go directly to VITE_API_BASE_URL
      : {
          server: {
            proxy: {
              '/api': {
                target: 'http://localhost:5167',
                changeOrigin: true,
              },
            },
          },
        }),
  }
})
