import { CommonModule } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { TranslatePipe } from '../../../pipes/translate.pipe';
import { ViewerAuthService } from '../../../services/viewer-auth.service';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, TranslatePipe],
  templateUrl: './login.html',
  styleUrls: ['./login.css']
})
export class LoginComponent {
  private auth = inject(ViewerAuthService);
  private router = inject(Router);
  public route = inject(ActivatedRoute);

  username = '';
  password = '';
  loading = signal(false);
  error = signal<string | null>(null);
  usernameInputError = signal<string | null>(null);

  onUsernameChange(value: string) {
    const filtered = this.filterChinese(value, 20);
    this.username = filtered;
    if ((value || '') !== filtered) {
      this.usernameInputError.set('auth.username_invalid');
      return;
    }
    this.usernameInputError.set(null);
  }

  isFormValid(): boolean {
    const username = (this.username || '').trim();
    const password = this.password || '';
    if (!username) return false;
    if (!this.isChineseOnly(username, 2, 20)) return false;
    if (!password) return false;
    return true;
  }

  submit() {
    if (this.loading()) return;
    this.error.set(null);
    this.loading.set(true);

    const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl') || '/';

    const username = (this.username || '').trim();
    const password = this.password || '';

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
    if (!password) {
      this.loading.set(false);
      this.error.set('auth.password_required');
      return;
    }

    this.auth.login({ username, password }).subscribe({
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
        }
        this.error.set('auth.error_login');
      }
    });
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
