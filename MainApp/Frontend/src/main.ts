import 'zone.js';
import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

// Apply theme as early as possible to avoid flash.
try {
  const raw = localStorage.getItem('goals247_prefs_v1');
  const obj = raw ? JSON.parse(raw) : null;
  const pref = obj?.theme ?? 'system';
  const prefersDark = window.matchMedia?.('(prefers-color-scheme: dark)')?.matches ?? false;
  const resolved = pref === 'dark' ? 'dark' : pref === 'light' ? 'light' : (prefersDark ? 'dark' : 'light');
  if (resolved === 'dark') document.documentElement.dataset['theme'] = 'dark';
} catch {
  // ignore
}

bootstrapApplication(App, appConfig)
  .catch((err) => console.error(err));
