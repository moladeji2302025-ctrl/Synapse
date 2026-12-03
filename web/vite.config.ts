import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// The dashboard. face-demo.html stays a separate preview page served by scripts/serve.mjs.
export default defineConfig({
  plugins: [react()],
  server: { host: '127.0.0.1', port: 5173 },
  build: { rollupOptions: { input: 'index.html' } },
});
