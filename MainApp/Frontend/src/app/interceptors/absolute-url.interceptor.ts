import { DOCUMENT } from '@angular/common';
import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';

export const absoluteUrlInterceptor: HttpInterceptorFn = (req, next) => {
  if (typeof window !== 'undefined') {
    return next(req);
  }

  const url = req.url || '';
  if (!url.startsWith('/')) {
    return next(req);
  }

  let baseUrl = '';
  const backendHost = (globalThis as any)?.process?.env?.BACKEND_HOST as string | undefined;
  if (backendHost && (url.startsWith('/api/') || url.startsWith('/hubs/') || url === '/api' || url === '/hubs')) {
    baseUrl = `http://${backendHost}`;
  }

  if (!baseUrl) {
    try {
      const doc = inject(DOCUMENT) as any;
      const origin = doc?.location?.origin as string | undefined;
      if (origin) {
        baseUrl = origin;
      }
    } catch {
      baseUrl = '';
    }
  }

  if (!baseUrl) {
    return next(req);
  }

  return next(req.clone({ url: `${baseUrl}${url}` }));
};
