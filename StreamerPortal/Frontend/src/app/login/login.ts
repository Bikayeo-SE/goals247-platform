import { Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { Api } from '../services/api';
import { CommonModule } from '@angular/common';
import { AppHeader } from '../components/app-header/app-header';
import { TranslatePipe } from '../pipes/translate.pipe';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [FormsModule, CommonModule, AppHeader, TranslatePipe],
  templateUrl: './login.html',
  styleUrl: './login.scss',
})
export class Login {
  username = '';
  password = '';
  errorKey = '';
  loading = false;
  
  private api = inject(Api);
  private router = inject(Router);

  onSubmit() {
    this.errorKey = '';
    if (!this.username || !this.password) {
      this.errorKey = 'login.missing_fields';
      return;
    }

    this.loading = true;
    this.api.login({ username: this.username, password: this.password }).subscribe({
      next: (res) => {
        this.loading = false;
        localStorage.setItem('sp_token', res.token);
        localStorage.setItem('sp_role', res.role);
        localStorage.setItem('sp_profile_complete', String(res.profileComplete));
        if (res.nickname) {
          localStorage.setItem('sp_nickname', res.nickname);
        } else {
          localStorage.removeItem('sp_nickname');
        }
        if (res.role === 'Admin') {
          this.router.navigate(['/admin']);
        } else {
          this.router.navigate(['/streamer']);
        }
      },
      error: () => {
        this.loading = false;
        this.errorKey = 'login.invalid_credentials';
      }
    });
  }
}
