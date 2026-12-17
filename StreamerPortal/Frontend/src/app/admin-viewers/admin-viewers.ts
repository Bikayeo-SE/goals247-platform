import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { Subject } from 'rxjs';
import { debounceTime, distinctUntilChanged, takeUntil } from 'rxjs/operators';
import { Api, AdminViewerUserRow } from '../services/api';
import { AppHeader } from '../components/app-header/app-header';
import { TranslatePipe } from '../pipes/translate.pipe';

type ActiveFilter = 'ALL' | 'ACTIVE' | 'INACTIVE';

@Component({
  selector: 'app-admin-viewers',
  standalone: true,
  imports: [CommonModule, FormsModule, AppHeader, TranslatePipe],
  templateUrl: './admin-viewers.html',
  styleUrl: './admin-viewers.scss',
})
export class AdminViewers implements OnInit, OnDestroy {
  private api = inject(Api);
  private router = inject(Router);
  private destroy$ = new Subject<void>();
  private search$ = new Subject<string>();

  loading = false;
  errorKey = '';

  q = '';
  activeFilter: ActiveFilter = 'ALL';

  page = 1;
  pageSize = 50;
  total = 0;
  items: AdminViewerUserRow[] = [];

  toggling = new Set<string>();

  ngOnInit(): void {
    const token = localStorage.getItem('sp_token');
    const role = localStorage.getItem('sp_role');
    if (!token || role !== 'Admin') {
      this.router.navigate(['/login']);
      return;
    }

    this.search$
      .pipe(debounceTime(250), distinctUntilChanged(), takeUntil(this.destroy$))
      .subscribe((text) => {
        this.q = text;
        this.page = 1;
        this.fetch();
      });

    this.fetch();
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  onSearchChange(value: string) {
    this.search$.next(value || '');
  }

  onFilterChange() {
    this.page = 1;
    this.fetch();
  }

  fetch() {
    this.loading = true;
    this.errorKey = '';
    const active = this.activeFilter === 'ALL' ? null : this.activeFilter === 'ACTIVE';

    this.api
      .adminSearchViewers({
        q: this.q.trim() || undefined,
        active,
        page: this.page,
        pageSize: this.pageSize,
      })
      .subscribe({
        next: (res) => {
          this.items = Array.isArray(res?.items) ? res.items : [];
          this.total = typeof res?.total === 'number' ? res.total : 0;
          this.page = typeof res?.page === 'number' && res.page > 0 ? res.page : this.page;
          this.pageSize = typeof res?.pageSize === 'number' && res.pageSize > 0 ? res.pageSize : this.pageSize;
          this.loading = false;
        },
        error: (err: unknown) => {
          this.loading = false;
          this.errorKey = 'common.unauthorized';
          if (err instanceof HttpErrorResponse) {
            if (err.status === 401) {
              this.logout();
              return;
            }
            this.errorKey = 'admin.viewers_load_failed';
          }
        },
      });
  }

  get pageCount(): number {
    return Math.max(1, Math.ceil((this.total || 0) / (this.pageSize || 50)));
  }

  prevPage() {
    if (this.page <= 1) return;
    this.page -= 1;
    this.fetch();
  }

  nextPage() {
    if (this.page >= this.pageCount) return;
    this.page += 1;
    this.fetch();
  }

  toggleActive(row: AdminViewerUserRow) {
    if (!row?.id) return;
    const id = row.id;
    if (this.toggling.has(id)) return;

    const original = row.isActive;
    const next = !original;
    row.isActive = next;

    this.toggling.add(id);
    this.api.adminSetViewerActive(id, next).subscribe({
      next: (updated) => {
        this.toggling.delete(id);
        this.items = this.items.map((x) => (x.id === id ? updated : x));
      },
      error: (err: unknown) => {
        this.toggling.delete(id);
        row.isActive = original;
        if (err instanceof HttpErrorResponse && err.status === 401) {
          this.logout();
          return;
        }
        this.errorKey = 'admin.viewers_toggle_failed';
      },
    });
  }

  formatUtc(iso?: string | null): string {
    if (!iso) return '-';
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return '-';
    return d.toLocaleString();
  }

  logout() {
    localStorage.removeItem('sp_token');
    localStorage.removeItem('sp_role');
    localStorage.removeItem('sp_profile_complete');
    localStorage.removeItem('sp_nickname');
    localStorage.removeItem('sp_avatar_url');
    localStorage.removeItem('sp_avatar_updated_at');
    this.router.navigate(['/login']);
  }
}

