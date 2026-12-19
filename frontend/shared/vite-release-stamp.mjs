// Release build guard shared by the web app and the admin console (imported from their vite.config.ts).
//
// A production build must know the public API address, because the browser only lets the page talk to the
// addresses its Content-Security-Policy names. This plugin:
//   1. stops the build when VITE_API_BASE_URL is missing, is not https, or is still a placeholder;
//   2. writes that exact origin into the CSP of index.html (and of a staticwebapp.config.json, if one is added),
//      next to the Firebase Authentication hosts that sign-in needs.
// Local builds against http://localhost:5080 are allowed.
import { readFileSync, writeFileSync, existsSync } from 'node:fs';
import { join } from 'node:path';
import { loadEnv } from 'vite';

/** Firebase Authentication endpoints the sign-in pages call (kept in connect-src next to the API origin). */
export const FIREBASE_CONNECT = 'https://identitytoolkit.googleapis.com https://securetoken.googleapis.com https://www.googleapis.com';

export function releaseStamp() {
  let origin = '';
  let outDir = 'dist';
  return {
    name: 'findback-release-stamp',
    apply: 'build',
    configResolved(config) {
      outDir = join(config.root, config.build.outDir);
      const raw = (process.env.VITE_API_BASE_URL ?? loadEnv(config.mode, config.root, 'VITE_').VITE_API_BASE_URL ?? '').trim();
      let url;
      try {
        url = new URL(raw);
      } catch {
        throw new Error(
          'VITE_API_BASE_URL is not set. Set it to the public https address of the API, e.g. https://api.yourdomain.com ' +
          '(set it in .env.production or the build environment).',
        );
      }
      const local = url.hostname === 'localhost' || url.hostname === '127.0.0.1';
      if (!local && (url.protocol !== 'https:' || /example\.|\.invalid$/i.test(url.hostname)))
        throw new Error(`VITE_API_BASE_URL must be the real https address of the API (now "${raw}").`);
      origin = url.origin;
    },
    transformIndexHtml(html) {
      return html.replace(/connect-src 'self'[^;]*;/, `connect-src 'self' ${origin} ${FIREBASE_CONNECT};`);
    },
    closeBundle() {
      const swa = join(outDir, 'staticwebapp.config.json');
      if (!existsSync(swa)) return;
      const text = readFileSync(swa, 'utf8');
      if (!text.includes('__API_ORIGIN__')) throw new Error('staticwebapp.config.json has no __API_ORIGIN__ token in its CSP.');
      writeFileSync(swa, text.replaceAll('__API_ORIGIN__', origin));
    },
  };
}
