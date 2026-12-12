import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';

/**
 * Vite config for the Team Planner web client. In development the API (server/src/TeamPlanner.Api,
 * port 5090) is proxied, so the browser sees one origin and the session cookie works as in
 * production, where the API serves the built client from its wwwroot folder.
 */
const api = 'http://localhost:5090';
const proxy = { '/api': api, '/auth': api, '/signin-oidc': api, '/signout-callback-oidc': api, '/health': api };

export default defineConfig({
  plugins: [react()],
  server: { port: 5174, proxy },
  preview: { port: 5174, proxy },
  build: { outDir: 'dist' },
  test: { environment: 'node' },
});
