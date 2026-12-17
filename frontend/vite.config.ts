import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: process.env.VITE_API_PROXY_TARGET || 'http://localhost:5130',
        changeOrigin: true,
        secure: false,
      }
    }
  },
  build: {
    rolldownOptions: {
      output: {
        codeSplitting: {
          groups: [
            { name: 'vendor-react', test: /node_modules[\\/](react|react-dom)[\\/]/ },
            { name: 'vendor-icons', test: /node_modules[\\/]lucide-react[\\/]/ },
            { name: 'entity-workspaces', test: /src[\\/]entities[\\/]/ },
            { name: 'audit-workflows', test: /src[\\/]components[\\/](audits|submissions)[\\/]/ },
          ]
        }
      }
    }
  }
})
