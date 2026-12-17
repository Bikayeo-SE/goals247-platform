import { Routes } from '@angular/router';
import { HomeComponent } from './pages/home/home';
import { MatchesComponent } from './pages/matches/matches';
import { homeRedirectGuard } from './guards/home-redirect.guard';

export const routes: Routes = [
  { path: '', component: HomeComponent, canActivate: [homeRedirectGuard] },
  { path: 'matches', component: MatchesComponent },
  { path: 'news/tag/:tag', loadComponent: () => import('./pages/news-tag/news-tag').then(m => m.NewsTagComponent) },
  { path: 'news/:id', loadComponent: () => import('./pages/news-detail/news-detail').then(m => m.NewsDetailComponent) },
  {
    path: 'world-cup',
    loadComponent: () => import('./pages/world-cup/world-cup').then(m => m.WorldCupComponent),
    children: [
      { path: '', redirectTo: 'overview', pathMatch: 'full' },
      { path: 'overview', loadComponent: () => import('./pages/world-cup/overview/world-cup-overview').then(m => m.WorldCupOverviewComponent) },
      { path: 'schedule', loadComponent: () => import('./pages/world-cup/schedule/world-cup-schedule').then(m => m.WorldCupScheduleComponent) },
      { path: 'groups', loadComponent: () => import('./pages/world-cup/groups/world-cup-groups').then(m => m.WorldCupGroupsComponent) },
      { path: 'bracket', loadComponent: () => import('./pages/world-cup/bracket/world-cup-bracket').then(m => m.WorldCupBracketComponent) },
      { path: 'teams', loadComponent: () => import('./pages/world-cup/teams/world-cup-teams').then(m => m.WorldCupTeamsComponent) },
      // Removed from World Cup module (keep redirects for old links)
      { path: 'digest', redirectTo: 'overview', pathMatch: 'full' },
      { path: 'news', redirectTo: 'overview', pathMatch: 'full' }
    ]
  },
  { path: 'standings', loadComponent: () => import('./pages/standings/standings').then(m => m.StandingsComponent) },
  { path: 'oracle', loadComponent: () => import('./pages/oracle/oracle').then(m => m.OracleComponent) },
  { path: 'oracle/:fixtureId', loadComponent: () => import('./pages/oracle-detail/oracle-detail').then(m => m.OracleDetailComponent) },
  { path: 'teams', loadComponent: () => import('./pages/teams/teams').then(m => m.TeamsComponent) },
  { path: 'teams/:id', loadComponent: () => import('./pages/team-detail/team-detail').then(m => m.TeamDetailComponent) },
  { path: 'players/:id', loadComponent: () => import('./pages/player-detail/player-detail').then(m => m.PlayerDetailComponent) },
  { path: 'match/:id', loadComponent: () => import('./pages/match-detail/match-detail').then(m => m.MatchDetailComponent) },
  { path: 'auth/login', loadComponent: () => import('./pages/auth/login/login').then(m => m.LoginComponent) },
  { path: 'auth/register', loadComponent: () => import('./pages/auth/register/register').then(m => m.RegisterComponent) },
  { path: 'account', loadComponent: () => import('./pages/account/account').then(m => m.AccountComponent) },
  { path: 'livestream', loadComponent: () => import('./pages/livestream/list/livestream-list').then(m => m.LivestreamListComponent) },
  { path: 'livestream/guide', loadComponent: () => import('./pages/livestream/guide/livestream-guide').then(m => m.LivestreamGuideComponent) },
  { path: 'livestream/:id', loadComponent: () => import('./pages/livestream/detail/livestream-detail').then(m => m.LivestreamDetailComponent) },
  { path: '**', redirectTo: '' }
];
