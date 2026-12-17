import { CommonModule } from '@angular/common';
import { Component, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { Api } from '../services/api';
import { AppHeader } from '../components/app-header/app-header';
import { TranslatePipe } from '../pipes/translate.pipe';

@Component({
  selector: 'app-admin-settings',
  standalone: true,
  imports: [CommonModule, FormsModule, AppHeader, TranslatePipe],
  templateUrl: './admin-settings.html',
  styleUrl: './admin-settings.scss',
})
export class AdminSettings implements OnInit {
  private api = inject(Api);
  private router = inject(Router);

  loading = false;
  saving = false;
  errorKey = '';
  saved = false;

  days = 0;
  maxDays = 30;

  ngOnInit(): void {
    const token = localStorage.getItem('sp_token');
    const role = localStorage.getItem('sp_role');
    if (!token || role !== 'Admin') {
      this.router.navigate(['/login']);
      return;
    }

    this.fetch();
  }

  fetch() {
    this.loading = true;
    this.errorKey = '';
    this.api.adminGetViewerActivationDelayDays().subscribe({
      next: (res) => {
        this.days = typeof res?.days === 'number' ? res.days : 0;
        this.loading = false;
      },
      error: (err: unknown) => {
        this.loading = false;
        this.errorKey = 'admin_settings.load_failed';
        if (err instanceof HttpErrorResponse && err.status === 401) {
          this.logout();
        }
      },
    });
  }

  save() {
    if (this.saving) return;
    this.saved = false;
    this.errorKey = '';
    const d = Math.max(0, Math.min(this.maxDays, Math.floor(Number(this.days) || 0)));
    this.days = d;

    this.saving = true;
    this.api.adminSetViewerActivationDelayDays(d).subscribe({
      next: (res) => {
        this.days = typeof res?.days === 'number' ? res.days : d;
        this.saving = false;
        this.saved = true;
        setTimeout(() => (this.saved = false), 1600);
      },
      error: (err: unknown) => {
        this.saving = false;
        this.errorKey = 'admin_settings.save_failed';
        if (err instanceof HttpErrorResponse && err.status === 401) {
          this.logout();
        }
      },
    });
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

