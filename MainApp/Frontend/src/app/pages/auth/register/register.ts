import { CommonModule } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { TranslatePipe } from '../../../pipes/translate.pipe';
import { ViewerAuthService } from '../../../services/viewer-auth.service';

@Component({
  selector: 'app-register',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, TranslatePipe],
  templateUrl: './register.html',
  styleUrls: ['./register.css']
})
export class RegisterComponent {
  private auth = inject(ViewerAuthService);
  private router = inject(Router);
  public route = inject(ActivatedRoute);

  username = '';
  name = '';
  password = '';
  confirmPassword = '';
  phoneNumber = '';

  loading = signal(false);
  error = signal<string | null>(null);
  usernameInputError = signal<string | null>(null);
  nameInputError = signal<string | null>(null);

  onUsernameChange(value: string) {
    const filtered = this.filterChinese(value, 20);
    this.username = filtered;
    if ((value || '') !== filtered) {
      this.usernameInputError.set('auth.username_invalid');
      return;
    }
    this.usernameInputError.set(null);
  }

  onNameChange(value: string) {
    const filtered = this.filterChinese(value, 30);
    this.name = filtered;
    if ((value || '') !== filtered) {
      this.nameInputError.set('auth.name_invalid');
      return;
    }
    this.nameInputError.set(null);
  }

  isFormValid(): boolean {
    const username = (this.username || '').trim();
    const name = (this.name || '').trim();
    const password = this.password || '';
    const confirm = this.confirmPassword || '';
    const phoneNormalized = this.normalizePhone(this.phoneNumber);

    if (!username) return false;
    if (!this.isChineseOnly(username, 2, 20)) return false;
    if (!name) return false;
    if (!this.isChineseOnly(name, 2, 30)) return false;
    if (!password) return false;
    if (password.length < 6) return false;
    if (password !== confirm) return false;
    if (phoneNormalized && !/^\+?[0-9]{8,15}$/.test(phoneNormalized)) return false;
    return true;
  }

  submit() {
    if (this.loading()) return;
    this.error.set(null);
    this.loading.set(true);

    const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl') || '/';

    const username = (this.username || '').trim();
    const name = (this.name || '').trim();
    const password = this.password || '';
    const confirm = this.confirmPassword || '';
    const phoneNormalized = this.normalizePhone(this.phoneNumber);

    if (!username) {
      this.loading.set(false);
      this.error.set('auth.username_required');
      return;
    }
    if (!this.isChineseOnly(username, 2, 20)) {
      this.loading.set(false);
      this.error.set('auth.username_invalid');
      return;
    }
    if (!name) {
      this.loading.set(false);
      this.error.set('auth.name_required');
      return;
    }
    if (!this.isChineseOnly(name, 2, 30)) {
      this.loading.set(false);
      this.error.set('auth.name_invalid');
      return;
    }
    if (!password) {
      this.loading.set(false);
      this.error.set('auth.password_required');
      return;
    }
    if (password.length < 6) {
      this.loading.set(false);
      this.error.set('auth.password_too_short');
      return;
    }
    if (password !== confirm) {
      this.loading.set(false);
      this.error.set('auth.password_mismatch');
      return;
    }
    if (phoneNormalized && !/^\+?[0-9]{8,15}$/.test(phoneNormalized)) {
      this.loading.set(false);
      this.error.set('auth.phone_invalid');
      return;
    }

    this.auth
      .register({
        username,
        name,
        password,
        phoneNumber: phoneNormalized ? phoneNormalized : undefined
      })
      .subscribe({
        next: () => {
          this.loading.set(false);
          this.router.navigateByUrl(returnUrl);
        },
        error: (err: unknown) => {
          this.loading.set(false);
          if (err instanceof HttpErrorResponse) {
            const code = (err.error?.message || '').toString();
            if (code) {
              this.error.set(`auth.${code}`);
              return;
            }
            if (err.status === 409) {
              this.error.set('auth.username_exists');
              return;
            }
          }
          this.error.set('auth.error_register');
        }
      });
  }

  private normalizePhone(phone: string): string {
    const trimmed = (phone || '').trim();
    if (!trimmed) return '';
    let out = '';
    for (let i = 0; i < trimmed.length; i++) {
      const c = trimmed[i];
      if (c >= '0' && c <= '9') out += c;
      else if (c === '+' && out.length === 0) out += c;
    }
    return out;
  }

  private filterChinese(value: string, maxLen: number): string {
    const raw = (value || '').replace(/[^\u3400-\u4DBF\u4E00-\u9FFF\uF900-\uFAFF]/g, '');
    return raw.length > maxLen ? raw.slice(0, maxLen) : raw;
  }

  private isChineseOnly(value: string, minLen: number, maxLen: number): boolean {
    const v = (value || '').trim();
    if (v.length < minLen || v.length > maxLen) return false;
    return !/[^\u3400-\u4DBF\u4E00-\u9FFF\uF900-\uFAFF]/.test(v);
  }
}
