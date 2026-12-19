import { defineConfig } from 'vitest/config';
import { loadEnv } from 'vite';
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

/**
 * Every "sign-up does not work" report on a developer machine so far had the same cause: the web dev server was
 * running and the API was not (on machines without SQL Server, `dotnet run` without `--launch-profile sqlite` stops at
 * startup). Say so in this terminal when the dev server starts, and again whenever the API stops answering.
 */
const apiCheck = {
  name: 'findback-api-check',
  apply: 'serve' as const,
  configureServer(server: { config: { logger: { warn: (m: string) => void; info: (m: string) => void } }; httpServer: { once: (e: string, f: () => void) => void } | null }) {
    const base = (process.env.VITE_API_BASE_URL ?? loadEnv('development', process.cwd(), 'VITE_').VITE_API_BASE_URL ?? 'http://localhost:5080').replace(/\/$/, '');
    const log = server.config.logger;
    let up: boolean | null = null;
    const check = async () => {
      let ok = false;
      try {
        ok = (await fetch(`${base}/health/live`, { signal: AbortSignal.timeout(2000) })).ok;
      } catch {
        ok = false;
      }
      if (ok === up) return;
      up = ok;
      if (ok) log.info(`  FindBack API answering at ${base}`);
      else log.warn(
        `\n  FindBack API is not answering at ${base}. Sign-up, sign-in and every signed-in page will fail.\n` +
        '  Start it from the backend folder (no SQL Server on this machine? use the SQLite profile):\n' +
        '    dotnet run --project src/FindBack.Api --launch-profile sqlite\n',
      );
    };
    server.httpServer?.once('listening', () => {
      void check();
      setInterval(() => void check(), 15_000).unref();
    });
  },
};

export default defineConfig({
  plugins: [react(), devCsp, apiCheck, releaseStamp()],
  resolve: { alias: { '@shared': fileURLToPath(new URL('../shared', import.meta.url)) } },
  server: { port: 5174, strictPort: true },
  test: { environment: 'node' },
});
