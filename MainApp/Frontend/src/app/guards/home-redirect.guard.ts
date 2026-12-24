import { inject } from '@angular/core';
import { Router, UrlTree } from '@angular/router';
import { catchError, map, of, take } from 'rxjs';
import { LivestreamService } from '../services/livestream.service';

/**
 * If user enters the home page and there is any active live room,
 * redirect to /livestream (live page).
 */
export const homeRedirectGuard = () => {
  const router = inject(Router);
  const livestream = inject(LivestreamService);

  return livestream.getRooms().pipe(
    take(1),
    map((rooms) => {
      const hasLive = (rooms || []).some((r) => !!r?.isActive);
      return hasLive ? (router.parseUrl('/livestream') as UrlTree) : true;
    }),
    catchError(() => of(true))
  );
};

