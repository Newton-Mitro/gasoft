export const appBrandingConfig: { appName: string; mainAppUrl: string; posAppUrl: string } = {
  appName: 'Finora',
  mainAppUrl: 'http://localhost:4200',
  posAppUrl: 'http://pos.localhost:4201',
};

export function safePublicBaseUrl(value: string | null | undefined, fallback: string): string {
  if (!value) return fallback;
  try {
    const url = new URL(value);
    return url.protocol === 'http:' || url.protocol === 'https:' ? url.origin : fallback;
  } catch {
    return fallback;
  }
}
