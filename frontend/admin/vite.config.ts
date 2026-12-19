import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';
import { fileURLToPath, URL } from 'node:url';
// Plain JS helper shared by both apps: stops a release build without the real API address and stamps it into the CSP.
import { releaseStamp } from '../shared/vite-release-stamp.mjs';


/**
 * The dev server injects an inline script (React Fast Refresh preamble) and a websocket for HMR, which the strict
 * production CSP in index.html blocks. Relax the policy for `vite` (serve) only; `vite build` keeps the strict one.
 */
const devCsp = {
  name: 'findback-dev-csp',
  apply: 'serve' as const,
  transformIndexHtml(html: string) {
    return html.replace("script-src 'self'", "script-src 'self' 'unsafe-inline'")
      .replace(/connect-src 'self'[^;]*;/, "connect-src 'self' ws: http://localhost:5080 https:;");
  },
};

export default defineConfig({
  plugins: [react(), devCsp, releaseStamp()],
  resolve: { alias: { '@shared': fileURLToPath(new URL('../shared', import.meta.url)) } },
  server: { port: 5173, strictPort: true },
  test: { environment: 'node' },
});
