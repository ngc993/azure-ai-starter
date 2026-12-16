import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'
import { fileURLToPath } from 'node:url'

export default defineConfig({
  plugins: [react()],
  build: {
    rolldownOptions: {
      input: {
        main: fileURLToPath(new URL('./index.html', import.meta.url)),
        redirect: fileURLToPath(new URL('./redirect.html', import.meta.url)),
      },
    },
  },
  server: {
    proxy: {
      '/api/identity': process.env.TEXT_API_URL || 'http://localhost:5261',
      '/api/profile': process.env.TEXT_API_URL || 'http://localhost:5261',
      '/api/text': process.env.TEXT_API_URL || 'http://localhost:5261',
      '/api/conversations': process.env.TEXT_API_URL || 'http://localhost:5261',
      '/api/agents': process.env.TEXT_API_URL || 'http://localhost:5261',
      '/api/admin': process.env.TEXT_API_URL || 'http://localhost:5261',
      '/api/voice': { target: process.env.VOICE_API_URL || 'http://localhost:5063', ws: true },
    },
  },
})

