import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router, RouterModule } from '@angular/router';
import { Api } from '../services/api';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { LiveSessionRealtime, LiveSessionRow } from '../services/live-session-realtime';
import { AppHeader } from '../components/app-header/app-header';
import { TranslatePipe } from '../pipes/translate.pipe';

@Component({
  selector: 'app-streamer',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule, AppHeader, TranslatePipe],
  templateUrl: './streamer.html',
  styleUrl: './streamer.scss',
})
export class Streamer implements OnInit, OnDestroy {
  loading = false;
  showKey = false;
  errorKey = '';
  title = '';
  rooms: any[] = [];
  modalOpen = false;
  modalData: any = null;
  profileLoading = false;
  profileComplete = true;
  profileErrorKey = '';
  activeTab: 'live' | 'history' = 'live';
  myUserId: string | null = null;
  liveRealtime: LiveSessionRow[] = [];
  copiedKey: string | null = null;
  
  // New fields for thumbnail and fixture
  thumbnailPreview: string | null = null;
  thumbnailFile: File | null = null;
  fixtureId: number | null = null;
  fixtures: any[] = [];
  fixturesLoading = false;
  
  private signalRUnsubscribe: (() => void) | null = null;
  private copiedTimeout: ReturnType<typeof setTimeout> | null = null;
  
  private api = inject(Api);
  private router = inject(Router);
  private liveRealtimeService = inject(LiveSessionRealtime);

  get liveRooms(): any[] {
    if (this.liveRealtime.length > 0) {
      return this.liveRealtime.map((r) => ({
        id: r.id,
        title: r.title,
        playUrl: r.playUrl,
        status: r.status,
        startDatetime: r.startDatetime,
        endDatetime: r.endDatetime,
        createdAt: r.createdAt,
      }));
    }
    return this.rooms.filter((r) => r?.status === 'live');
  }

  get historyRooms(): any[] {
    return this.rooms.filter((r) => r?.status !== 'live');
  }

  ngOnInit() {
    this.loadProfile();
    this.refreshRooms();

    this.signalRUnsubscribe = this.liveRealtimeService.init((rows) => {
      const userId = this.myUserId;
      if (!userId) {
        this.liveRealtime = [];
        return;
      }
      this.liveRealtime = (rows || []).filter((r) => r?.streamerId === userId && r?.status === 'live');
    });
  }

  ngOnDestroy(): void {
    if (this.signalRUnsubscribe) {
      this.signalRUnsubscribe();
      this.signalRUnsubscribe = null;
    }
    if (this.copiedTimeout) {
      clearTimeout(this.copiedTimeout);
      this.copiedTimeout = null;
    }
  }

  loadProfile() {
    this.profileLoading = true;
    this.profileErrorKey = '';
    this.api.getMe().subscribe({
      next: (me) => {
        this.profileLoading = false;
        this.myUserId = me.id;
        this.profileComplete = !!me.profileComplete;
        localStorage.setItem('sp_profile_complete', String(this.profileComplete));
        if (me.nickname) {
          localStorage.setItem('sp_nickname', me.nickname);
        }
      },
      error: (err: unknown) => {
        this.profileLoading = false;
        this.profileErrorKey = 'profile.load_failed';
        if (err instanceof HttpErrorResponse && err.status === 401) {
          this.logout();
        }
      },
    });
  }

  createLive() {
    if (!this.profileComplete) {
      this.errorKey = 'api.profile_required';
      return;
    }

    if (!this.title.trim()) {
      this.errorKey = 'common.required_fields';
      return;
    }

    this.loading = true;
    this.errorKey = '';
    this.showKey = false;

    // Convert thumbnail to base64 if provided
    let thumbnailBase64: string | null = null;
    if (this.thumbnailFile) {
      const reader = new FileReader();
      reader.onload = (e) => {
        thumbnailBase64 = e.target?.result as string;
        this.submitCreateLive(thumbnailBase64);
      };
      reader.onerror = () => {
        this.loading = false;
        this.errorKey = 'streamer.thumbnail_error';
      };
      reader.readAsDataURL(this.thumbnailFile);
    } else {
      this.submitCreateLive(null);
    }
  }

  private submitCreateLive(thumbnailBase64: string | null) {
    this.api.createLive(this.title.trim(), this.fixtureId, thumbnailBase64).subscribe({
      next: (res) => {
        this.loading = false;
        this.title = '';
        this.fixtureId = null;
        this.thumbnailFile = null;
        this.thumbnailPreview = null;
        this.modalData = res;
        this.modalOpen = true;
        this.refreshRooms();
      },
      error: (err: unknown) => {
        this.loading = false;
        if (err instanceof HttpErrorResponse) {
          if (err.status === 401) {
            this.logout();
            return;
          }
          const apiMessage = err.error?.message ? String(err.error.message) : '';
          if (apiMessage === 'Room title already exists.') {
            this.errorKey = 'api.room_title_exists';
            return;
          }
          if (apiMessage === 'Please complete your profile before creating a live room.') {
            this.errorKey = 'api.profile_required';
            return;
          }
        }
        this.errorKey = 'streamer.create_failed';
      },
    });
  }

  onThumbnailSelected(event: Event) {
    const input = event.target as HTMLInputElement;
    if (input.files && input.files[0]) {
      const file = input.files[0];
      
      // Validate file type
      if (!file.type.match(/image\/(jpeg|png)/)) {
        this.errorKey = 'streamer.invalid_image_type';
        return;
      }
      
      // Validate file size (max 5MB)
      if (file.size > 5 * 1024 * 1024) {
        this.errorKey = 'streamer.image_too_large';
        return;
      }
      
      this.thumbnailFile = file;
      
      // Create preview
      const reader = new FileReader();
      reader.onload = (e) => {
        this.thumbnailPreview = e.target?.result as string;
      };
      reader.readAsDataURL(file);
    }
  }

  loadFixtures() {
    this.fixturesLoading = true;
    // Call API to get upcoming/live fixtures
    // This assumes the API service has a method to get fixtures
    // For now, we'll implement a basic version
    this.api.getUpcomingFixtures().subscribe({
      next: (fixtures) => {
        this.fixtures = fixtures || [];
        this.fixturesLoading = false;
      },
      error: () => {
        this.fixturesLoading = false;
        this.fixtures = [];
      }
    });
  }

  clearThumbnail() {
    this.thumbnailFile = null;
    this.thumbnailPreview = null;
  }

  closeModal() {
    this.modalOpen = false;
    this.modalData = null;
    this.showKey = false;
  }

  refreshRooms() {
    this.api.listLives().subscribe({
      next: (rows: any) => {
        this.rooms = Array.isArray(rows) ? rows : [];
      },
      error: (err: unknown) => {
        if (err instanceof HttpErrorResponse && err.status === 401) {
          this.logout();
        }
      },
    });
  }

  toggleKey() {
    this.showKey = !this.showKey;
  }

  isCopied(key: string): boolean {
    return this.copiedKey === key;
  }

  private async copyText(text: string): Promise<boolean> {
    // Prefer modern Clipboard API when available & allowed (requires secure context in most browsers)
    try {
      if (navigator.clipboard && (window as any).isSecureContext) {
        await navigator.clipboard.writeText(text);
        return true;
      }
    } catch (err) {
      // Fall back below
      console.warn('Clipboard API failed, falling back', err);
    }

    // Fallback: execCommand('copy') for legacy browsers / non-secure contexts
    try {
      const textarea = document.createElement('textarea');
      textarea.value = text;
      textarea.setAttribute('readonly', '');
      textarea.style.position = 'fixed';
      textarea.style.top = '-1000px';
      textarea.style.left = '-1000px';
      textarea.style.opacity = '0';
      textarea.style.pointerEvents = 'none';

      document.body.appendChild(textarea);
      textarea.focus();
      textarea.select();
      textarea.setSelectionRange(0, textarea.value.length);

      const ok = document.execCommand('copy');
      document.body.removeChild(textarea);
      return ok;
    } catch (err) {
      console.error('Failed to copy', err);
      return false;
    }
  }

  async copyToClipboard(text: string, key: string) {
    const ok = await this.copyText(text);
    if (!ok) return;

    this.copiedKey = key;
    if (this.copiedTimeout) {
      clearTimeout(this.copiedTimeout);
    }
    this.copiedTimeout = setTimeout(() => {
      if (this.copiedKey === key) {
        this.copiedKey = null;
      }
    }, 1800);
  }

  durationText(room: any): string {
    const start = room?.startDatetime ? new Date(room.startDatetime) : null;
    const end = room?.endDatetime ? new Date(room.endDatetime) : null;
    if (!start || Number.isNaN(start.getTime())) {
      return '-';
    }

    const to = end && !Number.isNaN(end.getTime()) ? end : (room?.status === 'live' ? new Date() : null);
    if (!to) {
      return '-';
    }

    const seconds = Math.max(0, Math.floor((to.getTime() - start.getTime()) / 1000));
    const h = Math.floor(seconds / 3600);
    const m = Math.floor((seconds % 3600) / 60);
    const s = seconds % 60;
    if (h > 0) {
      return `${h}h ${m}m`;
    }
    if (m > 0) {
      return `${m}m ${s}s`;
    }
    return `${s}s`;
  }

  logout() {
    localStorage.removeItem('sp_token');
    localStorage.removeItem('sp_role');
    localStorage.removeItem('sp_profile_complete');
    localStorage.removeItem('sp_nickname');
    this.router.navigate(['/login']);
  }
}
