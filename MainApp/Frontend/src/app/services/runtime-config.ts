export type RuntimeConfig = {
  oracleRefreshIntervalMs?: string | number;
  adsenseEnabled?: boolean | 'true' | 'false' | string;
  adsenseClient?: string;
  adsenseSlots?: Record<string, string>;
};

export function getRuntimeConfig(): RuntimeConfig {
  if (typeof window === 'undefined') return {};
  return ((window as any).__MAINAPP_CONFIG__ as RuntimeConfig) || {};
}

export function getOracleRefreshIntervalMs(fallbackMs = 5 * 60 * 1000): number {
  const raw = getRuntimeConfig().oracleRefreshIntervalMs;
  const value = typeof raw === 'number' ? raw : Number(raw);
  if (!Number.isFinite(value)) return fallbackMs;
  return Math.min(Math.max(value, 10_000), 60 * 60 * 1000);
}

function parseBool(raw: unknown, fallback = false): boolean {
  if (typeof raw === 'boolean') return raw;
  if (typeof raw === 'string') {
    const v = raw.trim().toLowerCase();
    if (v === 'true' || v === '1' || v === 'yes') return true;
    if (v === 'false' || v === '0' || v === 'no') return false;
  }
  return fallback;
}

export function isAdsenseEnabled(): boolean {
  return parseBool(getRuntimeConfig().adsenseEnabled, false);
}

export function getAdsenseClient(): string | null {
  const client = (getRuntimeConfig().adsenseClient || '').trim();
  return client.length > 0 ? client : null;
}

export function getAdsenseSlot(slotKey: string): string | null {
  const slots = getRuntimeConfig().adsenseSlots || {};
  const raw = (slots as any)[slotKey];
  const slot = typeof raw === 'string' ? raw.trim() : '';
  return slot.length > 0 ? slot : null;
}

