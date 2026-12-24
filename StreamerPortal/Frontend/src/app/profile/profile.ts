import { ChangeDetectorRef, Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Api } from '../services/api';
import { HttpErrorResponse } from '@angular/common/http';
import { AppHeader } from '../components/app-header/app-header';
import { TranslatePipe } from '../pipes/translate.pipe';
import { finalize } from 'rxjs/operators';

@Component({
  selector: 'app-profile',
  standalone: true,
  imports: [CommonModule, FormsModule, AppHeader, TranslatePipe],
  templateUrl: './profile.html',
  styleUrl: './profile.scss',
})
export class Profile implements OnInit {
  role: 'Admin' | 'Streamer' | null = null;

  loading = false;
  saving = false;
  errorKey = '';
  successKey = '';

  avatarUrl: string | null = null;
  avatarBusy = false;
  avatarErrorKey = '';

  name = '';
  nickname = '';
  birthday = '';
  email = '';

  private api = inject(Api);
  private router = inject(Router);
  private cdr = inject(ChangeDetectorRef);

  ngOnInit(): void {
    const token = localStorage.getItem('sp_token');
    const role = localStorage.getItem('sp_role');
    if (!token || !role) {
      this.router.navigate(['/login']);
      return;
    }
    this.role = role === 'Admin' ? 'Admin' : 'Streamer';
    this.load();
  }

  load() {
    this.loading = true;
    this.errorKey = '';
    this.successKey = '';
    this.avatarErrorKey = '';
    this.api.getMe().subscribe({
      next: (me) => {
        this.loading = false;
        this.name = me.name || '';
        this.nickname = me.nickname || '';
        this.email = me.email || '';
        this.birthday = me.birthday ? String(me.birthday).substring(0, 10) : '';
        this.avatarUrl = me.avatarUrl || null;
        localStorage.setItem('sp_avatar_url', this.avatarUrl || '');
        localStorage.setItem('sp_avatar_updated_at', me.avatarUpdatedAt || '');
      },
      error: (err: unknown) => {
        this.loading = false;
        this.errorKey = 'profile.load_failed';
        if (err instanceof HttpErrorResponse && err.status === 401) {
          localStorage.removeItem('sp_token');
          localStorage.removeItem('sp_role');
          this.router.navigate(['/login']);
        }
      },
    });
  }

  save() {
    this.errorKey = '';
    this.successKey = '';

    if (!this.name.trim() || !this.nickname.trim() || !this.email.trim() || !this.birthday) {
      this.errorKey = 'common.required_fields';
      return;
    }

    this.saving = true;
    this.api.updateMyProfile({
      name: this.name.trim(),
      nickname: this.nickname.trim(),
      email: this.email.trim(),
      birthday: this.birthday,
    }).subscribe({
      next: (me) => {
        this.saving = false;
        this.successKey = 'profile.saved';
        this.name = me.name || '';
        this.nickname = me.nickname || '';
        this.email = me.email || '';
        this.birthday = me.birthday ? String(me.birthday).substring(0, 10) : '';
        this.avatarUrl = me.avatarUrl || this.avatarUrl;
        localStorage.setItem('sp_avatar_url', this.avatarUrl || '');
        localStorage.setItem('sp_avatar_updated_at', me.avatarUpdatedAt || localStorage.getItem('sp_avatar_updated_at') || '');
      },
      error: (err: unknown) => {
        this.saving = false;
        if (err instanceof HttpErrorResponse) {
          if (err.status === 401) {
            localStorage.removeItem('sp_token');
            localStorage.removeItem('sp_role');
            this.router.navigate(['/login']);
            return;
          }
          const apiMessage = err.error?.message ? String(err.error.message) : '';
          if (apiMessage === 'Nickname already exists.') {
            this.errorKey = 'api.nickname_exists';
            return;
          }
        }
        this.errorKey = 'profile.save_failed';
      },
    });
  }

  onAvatarLoadError() {
    this.avatarUrl = null;
    localStorage.setItem('sp_avatar_url', '');
    this.cdr.detectChanges();
  }

  async onAvatarSelected(event: Event) {
    const input = event.target as HTMLInputElement;
    const file = input.files && input.files.length ? input.files[0] : null;
    input.value = '';
    if (!file) {
      return;
    }
    if (!['image/png', 'image/jpeg', 'image/webp'].includes(file.type)) {
      this.avatarErrorKey = 'profile.avatar_invalid';
      return;
    }

    this.avatarBusy = true;
    this.avatarErrorKey = '';
    this.successKey = '';

    try {
      const resized = await this.resizeAvatar(file);
      this.api.uploadMyAvatar(resized).pipe(
        finalize(() => {
          this.avatarBusy = false;
          this.cdr.detectChanges();
        })
      ).subscribe({
        next: (res) => {
          this.avatarUrl = res.avatarUrl ? `${res.avatarUrl}&_=${Date.now()}` : null;
          localStorage.setItem('sp_avatar_url', this.avatarUrl || '');
          localStorage.setItem('sp_avatar_updated_at', res.avatarUpdatedAt || '');
          this.successKey = 'profile.avatar_saved';
          this.cdr.detectChanges();
        },
        error: () => {
          this.avatarErrorKey = 'profile.avatar_upload_failed';
          this.cdr.detectChanges();
        },
      });
    } catch {
      this.avatarBusy = false;
      this.avatarErrorKey = 'profile.avatar_upload_failed';
      this.cdr.detectChanges();
    }
  }

  deleteAvatar() {
    this.avatarBusy = true;
    this.avatarErrorKey = '';
    this.successKey = '';
    this.api.deleteMyAvatar().pipe(
      finalize(() => {
        this.avatarBusy = false;
        this.cdr.detectChanges();
      })
    ).subscribe({
      next: () => {
        this.avatarUrl = null;
        localStorage.setItem('sp_avatar_url', '');
        localStorage.setItem('sp_avatar_updated_at', '');
        this.successKey = 'profile.avatar_deleted';
        this.cdr.detectChanges();
      },
      error: () => {
        this.avatarErrorKey = 'profile.avatar_delete_failed';
        this.cdr.detectChanges();
      },
    });
  }

  private resizeAvatar(file: File): Promise<File> {
    const size = 256;
    return new Promise((resolve, reject) => {
      const reader = new FileReader();
      reader.onerror = () => reject(new Error('read'));
      reader.onload = () => {
        const img = new Image();
        img.onerror = () => reject(new Error('image'));
        img.onload = () => {
          const canvas = document.createElement('canvas');
          canvas.width = size;
          canvas.height = size;
          const ctx = canvas.getContext('2d');
          if (!ctx) {
            reject(new Error('ctx'));
            return;
          }
          const s = Math.min(img.width, img.height);
          const sx = Math.floor((img.width - s) / 2);
          const sy = Math.floor((img.height - s) / 2);
          ctx.drawImage(img, sx, sy, s, s, 0, 0, size, size);

          const tryWebp = canvas.toDataURL('image/webp', 0.9);
          const isWebp = tryWebp.startsWith('data:image/webp');
          const dataUrl = isWebp ? tryWebp : canvas.toDataURL('image/jpeg', 0.9);
          const type = isWebp ? 'image/webp' : 'image/jpeg';
          const base64 = dataUrl.split(',')[1] || '';
          const bytes = Uint8Array.from(atob(base64), (c) => c.charCodeAt(0));
          resolve(new File([bytes], isWebp ? 'avatar.webp' : 'avatar.jpg', { type }));
        };
        img.src = String(reader.result);
      };
      reader.readAsDataURL(file);
    });
  }
}
