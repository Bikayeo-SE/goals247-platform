import { Routes } from '@angular/router';
import { Login } from './login/login';
import { Streamer } from './streamer/streamer';
import { Admin } from './admin/admin';
import { AdminUsers } from './admin-users/admin-users';
import { AdminLiveHours } from './admin-live-hours/admin-live-hours';
import { AdminLiveHoursDetail } from './admin-live-hours-detail/admin-live-hours-detail';
import { AdminSettings } from './admin-settings/admin-settings';
import { AdminViewers } from './admin-viewers/admin-viewers';
import { Profile } from './profile/profile';

export const routes: Routes = [
  { path: 'login', component: Login },
  { path: 'streamer', component: Streamer },
  { path: 'admin', component: Admin },
  { path: 'admin/settings', component: AdminSettings },
  { path: 'admin/live-hours', component: AdminLiveHours },
  { path: 'admin/live-hours/:id', component: AdminLiveHoursDetail },
  { path: 'admin/users', component: AdminUsers },
  { path: 'admin/viewers', component: AdminViewers },
  { path: 'profile', component: Profile },
  { path: '', redirectTo: '/login', pathMatch: 'full' },
  { path: '**', redirectTo: '/login' }
];
