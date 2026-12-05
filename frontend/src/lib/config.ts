export const config = {
  apiBase: (import.meta.env.VITE_API_BASE_URL as string | undefined)?.replace(/\/$/, '') ?? 'http://localhost:5000',
  supabaseUrl: import.meta.env.VITE_SUPABASE_URL as string | undefined,
  supabaseAnonKey: import.meta.env.VITE_SUPABASE_ANON_KEY as string | undefined,
  authMode: ((import.meta.env.VITE_AUTH_MODE as string | undefined) ?? 'supabase') as 'supabase' | 'mock',
  timezone: 'Asia/Karachi',
  /** Which home layout `/` shows: classic | 1 (Stadium) | 2 (Editorial) | 3 (Order of play) | 4 (Sports hub) | 5 (Pocket feed). */
  homeVariant: ((import.meta.env.VITE_HOME_VARIANT as string | undefined) ?? '1'),
};
export const isMock = config.authMode === 'mock';

// Safety net: the dev mock (fake auth + fake API) must never be shipped in a production build.
if (import.meta.env.PROD && config.authMode === 'mock') throw new Error('VITE_AUTH_MODE=mock is not allowed in a production build.');
