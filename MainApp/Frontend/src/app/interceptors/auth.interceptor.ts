import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { ViewerAuthService } from '../services/viewer-auth.service';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(ViewerAuthService);
  const token = auth.token();
  if (!token) return next(req);

  const url = req.url || '';
  if (!url.startsWith('/api/')) return next(req);

  return next(
    req.clone({
      setHeaders: {
        Authorization: `Bearer ${token}`
      }
    })
  );
};

