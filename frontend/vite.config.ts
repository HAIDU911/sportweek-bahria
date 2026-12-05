/// <reference types="vitest" />
import { defineConfig, loadEnv } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig(({ mode }) => {
  // Fail the BUILD (not the user's browser) if fake auth would ship, or required public settings are missing.
  if (mode === 'production') {
    const env = loadEnv(mode, process.cwd(), 'VITE_');
    const e = { ...env, ...Object.fromEntries(Object.entries(process.env).filter(([k]) => k.startsWith('VITE_'))) } as Record<string, string | undefined>;
    if (e.VITE_AUTH_MODE === 'mock') throw new Error('Refusing to build: VITE_AUTH_MODE=mock must never be used for a production build.');
    if (!process.env.CI_SKIP_ENV_CHECK && (!e.VITE_SUPABASE_URL || !e.VITE_SUPABASE_ANON_KEY || !e.VITE_API_BASE_URL))
      console.warn('\n⚠  VITE_SUPABASE_URL / VITE_SUPABASE_ANON_KEY / VITE_API_BASE_URL are not set — this build cannot sign anyone in.\n');
  }
  return {
    plugins: [react()],
    server: { port: 5173 },
    build: { sourcemap: false, target: 'es2022' },
    test: { environment: 'jsdom', globals: true, setupFiles: ['./src/test-setup.ts'], css: false },
  };
});
