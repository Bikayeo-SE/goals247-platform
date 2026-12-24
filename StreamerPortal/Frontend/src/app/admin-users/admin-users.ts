import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Api, AdminStreamerRateRow, AdminStreamerRatesResponse, AdminUserRow } from '../services/api';
import { HttpErrorResponse } from '@angular/common/http';
import { AppHeader } from '../components/app-header/app-header';
import { TranslatePipe } from '../pipes/translate.pipe';

@Component({
  selector: 'app-admin-users',
  standalone: true,
  imports: [CommonModule, FormsModule, AppHeader, TranslatePipe],
  templateUrl: './admin-users.html',
  styleUrl: './admin-users.scss',
})
export class AdminUsers implements OnInit {
  users: AdminUserRow[] = [];
  loading = false;
  errorKey = '';

  editingUser: AdminUserRow | null = null;
  editName = '';
  editNickname = '';
  editBirthday = '';
  editEmail = '';
  rateLoading = false;
  rateErrorKey = '';
  rateCurrent: AdminStreamerRatesResponse['currentRate'] | null = null;
  rateHistory: AdminStreamerRateRow[] = [];
  addRatePerHour = '';
  addEffectiveFrom = '';

  private api = inject(Api);
  private router = inject(Router);

  ngOnInit(): void {
    const token = localStorage.getItem('sp_token');
    const role = localStorage.getItem('sp_role');
    if (!token || role !== 'Admin') {
      this.router.navigate(['/login']);
      return;
    }

    this.loadUsers();
  }

  loadUsers() {
    this.loading = true;
    this.errorKey = '';
    this.api.adminGetUsers().subscribe({
      next: (rows) => {
        this.users = Array.isArray(rows) ? rows : [];
        this.loading = false;
      },
      error: (err: unknown) => {
        this.loading = false;
        this.errorKey = 'admin.load_failed';
        if (err instanceof HttpErrorResponse && err.status === 401) {
          this.logout();
        }
      },
    });
  }

  openEdit(user: AdminUserRow) {
    this.editingUser = user;
    this.editName = user.name || '';
    this.editNickname = user.nickname || '';
    this.editEmail = user.email || '';
    this.editBirthday = user.birthday ? String(user.birthday).substring(0, 10) : '';
    this.loadRates(user.id);
  }

  closeEdit() {
    this.editingUser = null;
    this.editName = '';
    this.editNickname = '';
    this.editEmail = '';
    this.editBirthday = '';
    this.errorKey = '';
    this.rateLoading = false;
    this.rateErrorKey = '';
    this.rateCurrent = null;
    this.rateHistory = [];
    this.addRatePerHour = '';
    this.addEffectiveFrom = '';
  }

  saveEdit() {
    if (!this.editingUser) {
      return;
    }

    this.errorKey = '';
    if (!this.editName.trim() || !this.editNickname.trim() || !this.editEmail.trim() || !this.editBirthday) {
      this.errorKey = 'common.required_fields';
      return;
    }

    this.loading = true;
    this.api.adminUpdateUser(this.editingUser.id, {
      name: this.editName.trim(),
      nickname: this.editNickname.trim(),
      email: this.editEmail.trim(),
      birthday: this.editBirthday,
    }).subscribe({
      next: (updated) => {
        this.loading = false;
        this.users = this.users.map((u) => (u.id === updated.id ? updated : u));
        this.closeEdit();
      },
      error: (err: unknown) => {
        this.loading = false;
        if (err instanceof HttpErrorResponse) {
          if (err.status === 401) {
            this.logout();
            return;
          }
          const apiMessage = err.error?.message ? String(err.error.message) : '';
          if (apiMessage === 'Nickname already exists.') {
            this.errorKey = 'api.nickname_exists';
            return;
          }
        }
        this.errorKey = 'admin.save_failed';
      },
    });
  }

  loadRates(streamerId: string) {
    this.rateLoading = true;
    this.rateErrorKey = '';
    this.rateCurrent = null;
    this.rateHistory = [];

    this.api.adminGetStreamerRates(streamerId).subscribe({
      next: (data) => {
        this.rateLoading = false;
        this.rateCurrent = data?.currentRate || null;
        this.rateHistory = Array.isArray(data?.history) ? data.history : [];
      },
      error: (err: unknown) => {
        this.rateLoading = false;
        if (err instanceof HttpErrorResponse && err.status === 401) {
          this.logout();
          return;
        }
        this.rateErrorKey = 'rate.load_failed';
      },
    });
  }

  addRate() {
    if (!this.editingUser) {
      return;
    }

    this.rateErrorKey = '';
    const ratePerHour = Number(this.addRatePerHour);
    if (!ratePerHour || Number.isNaN(ratePerHour) || ratePerHour <= 0) {
      this.rateErrorKey = 'rate.invalid';
      return;
    }

    if (!this.addEffectiveFrom) {
      this.rateErrorKey = 'rate.invalid';
      return;
    }

    const dt = new Date(this.addEffectiveFrom);
    if (Number.isNaN(dt.getTime())) {
      this.rateErrorKey = 'rate.invalid';
      return;
    }

    this.rateLoading = true;
    this.api.adminAddStreamerRate(this.editingUser.id, { ratePerHour, effectiveFrom: dt.toISOString() }).subscribe({
      next: (data) => {
        this.rateLoading = false;
        this.rateCurrent = data?.currentRate || null;
        this.rateHistory = Array.isArray(data?.history) ? data.history : [];
        this.addRatePerHour = '';
      },
      error: (err: unknown) => {
        this.rateLoading = false;
        if (err instanceof HttpErrorResponse) {
          if (err.status === 401) {
            this.logout();
            return;
          }
          const apiMessage = err.error?.message ? String(err.error.message) : '';
          if (apiMessage === 'Rate effectiveFrom already exists.') {
            this.rateErrorKey = 'rate.effective_exists';
            return;
          }
        }
        this.rateErrorKey = 'rate.save_failed';
      },
    });
  }

  moneyText(value?: number | null): string {
    if (value === null || value === undefined || Number.isNaN(Number(value))) {
      return '-';
    }
    try {
      return new Intl.NumberFormat('zh-CN', { style: 'currency', currency: 'CNY', minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(
        Number(value)
      );
    } catch {
      return `${Number(value).toFixed(2)} CNY`;
    }
  }

  rateText(value?: number | null): string {
    if (value === null || value === undefined || Number.isNaN(Number(value))) {
      return '-';
    }
    return `${Number(value).toFixed(2)} CNY/h`;
  }

  logout() {
    localStorage.removeItem('sp_token');
    localStorage.removeItem('sp_role');
    localStorage.removeItem('sp_profile_complete');
    localStorage.removeItem('sp_nickname');
    this.router.navigate(['/login']);
  }
}
