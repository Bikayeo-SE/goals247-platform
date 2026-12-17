import { Injectable } from '@angular/core';
import { getAdsenseClient, getAdsenseSlot, isAdsenseEnabled } from './runtime-config';

declare global {
  interface Window {
    adsbygoogle?: unknown[];
  }
}

@Injectable({ providedIn: 'root' })
export class AdsenseService {
  public isEnabled(): boolean {
    return isAdsenseEnabled() && !!getAdsenseClient();
  }

  public client(): string | null {
    return getAdsenseClient();
  }

  public slot(slotKey: string): string | null {
    return getAdsenseSlot(slotKey);
  }

  /**
   * Safe push for SPA. Handles:
   * - ads disabled
   * - script not loaded yet
   * - adblock throwing errors
   */
  public pushSafe(retries = 6, delayMs = 250): void {
    if (typeof window === 'undefined') return;
    if (!this.isEnabled()) return;

    const w = window as any;
    if (!w.adsbygoogle) {
      if (retries <= 0) return;
      window.setTimeout(() => this.pushSafe(retries - 1, Math.min(delayMs * 1.6, 1500)), delayMs);
      return;
    }

    try {
      (w.adsbygoogle = w.adsbygoogle || []).push({});
    } catch {
      // Swallow to avoid noisy console when adblock is enabled.
    }
  }
}

