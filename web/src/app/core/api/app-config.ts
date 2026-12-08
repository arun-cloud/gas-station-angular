import { InjectionToken } from '@angular/core';

/** Loaded from /config.json at start-up so the same build runs in every environment. */
export interface AppConfig {
  apiBaseUrl: string;
}

export const APP_CONFIG = new InjectionToken<AppConfig>('APP_CONFIG');

export async function loadAppConfig(): Promise<AppConfig> {
  const res = await fetch('/config.json', { cache: 'no-store' });
  if (!res.ok) throw new Error(`Could not load /config.json (${res.status})`);
  const json = (await res.json()) as Partial<AppConfig>;
  return { apiBaseUrl: (json.apiBaseUrl ?? '').replace(/\/$/, '') };
}
