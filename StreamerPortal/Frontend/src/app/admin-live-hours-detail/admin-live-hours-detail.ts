import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { Api, AdminLiveHoursDetail as AdminLiveHoursDetailDto, AdminLiveHoursDetailSessionRow } from '../services/api';
import { AppHeader } from '../components/app-header/app-header';
import { TranslatePipe } from '../pipes/translate.pipe';

type Preset = 'today' | 'week' | 'month' | 'custom';

@Component({
  selector: 'app-admin-live-hours-detail',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule, AppHeader, TranslatePipe],
  templateUrl: './admin-live-hours-detail.html',
  styleUrl: './admin-live-hours-detail.scss',
})
export class AdminLiveHoursDetail implements OnInit {
  preset: Preset = 'month';
  customFrom = '';
  customTo = '';
  loading = false;
  errorKey = '';

  streamerId = '';
  streamerName = '';
  totalSeconds = 0;
  totalPay: number | null = null;
  sessionRows: AdminLiveHoursDetailSessionRow[] = [];
  currentFromIso = '';
  currentToIso = '';

  private api = inject(Api);
  private router = inject(Router);
  private route = inject(ActivatedRoute);

  ngOnInit(): void {
    const token = localStorage.getItem('sp_token');
    const role = localStorage.getItem('sp_role');
    if (!token || role !== 'Admin') {
      this.router.navigate(['/login']);
      return;
    }

    const id = this.route.snapshot.paramMap.get('id') || '';
    if (!id) {
      this.router.navigate(['/admin/live-hours']);
      return;
    }

    this.streamerId = id;

    const queryFrom = this.route.snapshot.queryParamMap.get('from');
    const queryTo = this.route.snapshot.queryParamMap.get('to');
    if (queryFrom && queryTo) {
      const parsed = this.parseIsoRange(queryFrom, queryTo);
      if (parsed) {
        this.preset = 'custom';
        this.customFrom = this.formatDateInput(parsed.from);
        this.customTo = this.formatDateInput(this.toInclusiveDate(parsed.to));
        this.load(parsed.from, parsed.to);
        return;
      }
    }

    const { from, to } = this.computePresetRange('month');
    this.customFrom = this.formatDateInput(from);
    this.customTo = this.formatDateInput(to);
    this.load(from, to);
  }

  setPreset(preset: Preset) {
    this.preset = preset;
    this.errorKey = '';

    if (preset === 'custom') {
      return;
    }

    const { from, to } = this.computePresetRange(preset);
    this.customFrom = this.formatDateInput(from);
    this.customTo = this.formatDateInput(to);
    this.load(from, to);
  }

  applyCustom() {
    this.errorKey = '';
    const parsed = this.parseCustomRange();
    if (!parsed) {
      this.errorKey = 'live_hours.invalid_range';
      return;
    }
    this.load(parsed.from, parsed.to);
  }

  durationText(seconds: number): string {
    const safe = Math.max(0, Math.floor(seconds || 0));
    const h = Math.floor(safe / 3600);
    const m = Math.floor((safe % 3600) / 60);
    if (h > 0) {
      return `${h}h ${m}m`;
    }
    return `${m}m`;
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

  private load(from: Date, to: Date) {
    if (!this.validateRange(from, to)) {
      this.errorKey = 'live_hours.invalid_range';
      return;
    }

    this.loading = true;
    this.errorKey = '';
    this.currentFromIso = from.toISOString();
    this.currentToIso = to.toISOString();

    this.api.adminGetLiveHoursDetail(this.streamerId, this.currentFromIso, this.currentToIso).subscribe({
      next: (data: AdminLiveHoursDetailDto) => {
        this.streamerName = data.streamerNickname || data.streamerUsername;
        this.totalSeconds = data.totalSeconds || 0;
        this.totalPay = data.totalPay ?? null;
        this.sessionRows = Array.isArray(data.sessions) ? data.sessions : [];
        this.loading = false;
      },
      error: (err: unknown) => {
        this.loading = false;
        if (err instanceof HttpErrorResponse) {
          if (err.status === 401) {
            this.logout();
            return;
          }
          if (err.status === 404) {
            this.router.navigate(['/admin/live-hours']);
            return;
          }
        }
        this.errorKey = 'live_hours.load_failed';
      },
    });
  }

  private parseIsoRange(fromIso: string, toIso: string): { from: Date; to: Date } | null {
    const from = new Date(fromIso);
    const to = new Date(toIso);
    if (Number.isNaN(from.getTime()) || Number.isNaN(to.getTime())) {
      return null;
    }
    return { from, to };
  }

  private parseCustomRange(): { from: Date; to: Date } | null {
    if (!this.customFrom || !this.customTo) {
      return null;
    }

    const from = this.parseDateInputStart(this.customFrom);
    const toExclusive = this.parseDateInputExclusiveEnd(this.customTo);
    if (!from || !toExclusive) {
      return null;
    }

    return { from, to: toExclusive };
  }

  private computePresetRange(preset: Exclude<Preset, 'custom'>): { from: Date; to: Date } {
    const now = new Date();
    if (preset === 'today') {
      return { from: new Date(now.getFullYear(), now.getMonth(), now.getDate(), 0, 0, 0, 0), to: now };
    }

    if (preset === 'week') {
      const start = new Date(now.getFullYear(), now.getMonth(), now.getDate(), 0, 0, 0, 0);
      const day = start.getDay();
      const delta = (day + 6) % 7;
      start.setDate(start.getDate() - delta);
      return { from: start, to: now };
    }

    return { from: new Date(now.getFullYear(), now.getMonth(), 1, 0, 0, 0, 0), to: now };
  }

  private validateRange(from: Date, to: Date): boolean {
    if (Number.isNaN(from.getTime()) || Number.isNaN(to.getTime())) {
      return false;
    }
    if (from.getTime() >= to.getTime()) {
      return false;
    }
    const days = (to.getTime() - from.getTime()) / (1000 * 60 * 60 * 24);
    return days <= 366;
  }

  private parseDateInputStart(value: string): Date | null {
    const parts = value.split('-').map((x) => Number(x));
    if (parts.length !== 3 || parts.some((n) => Number.isNaN(n))) {
      return null;
    }
    return new Date(parts[0], parts[1] - 1, parts[2], 0, 0, 0, 0);
  }

  private parseDateInputExclusiveEnd(value: string): Date | null {
    const start = this.parseDateInputStart(value);
    if (!start) {
      return null;
    }
    const next = new Date(start);
    next.setDate(next.getDate() + 1);
    return next;
  }

  private toInclusiveDate(exclusiveTo: Date): Date {
    if (
      exclusiveTo.getHours() === 0 &&
      exclusiveTo.getMinutes() === 0 &&
      exclusiveTo.getSeconds() === 0 &&
      exclusiveTo.getMilliseconds() === 0
    ) {
      const inclusive = new Date(exclusiveTo);
      inclusive.setDate(inclusive.getDate() - 1);
      return inclusive;
    }

    return exclusiveTo;
  }

  private formatDateInput(date: Date): string {
    const y = date.getFullYear();
    const m = String(date.getMonth() + 1).padStart(2, '0');
    const d = String(date.getDate()).padStart(2, '0');
    return `${y}-${m}-${d}`;
  }

  private logout() {
    localStorage.removeItem('sp_token');
    localStorage.removeItem('sp_role');
    localStorage.removeItem('sp_profile_complete');
    localStorage.removeItem('sp_nickname');
    this.router.navigate(['/login']);
  }
}
