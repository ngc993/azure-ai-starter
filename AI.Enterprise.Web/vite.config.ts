import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api/text': process.env.TEXT_API_URL || 'http://localhost:5261',
      '/api/conversations': process.env.TEXT_API_URL || 'http://localhost:5261',
      '/api/agents': process.env.TEXT_API_URL || 'http://localhost:5261',
      '/api/voice': { target: process.env.VOICE_API_URL || 'http://localhost:5063', ws: true },
    },
  },
})

