import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { ViewerAuthService } from '../../services/viewer-auth.service';

@Component({
  selector: 'app-account',
  standalone: true,
  imports: [CommonModule, RouterLink, TranslatePipe],
  templateUrl: './account.html',
  styleUrls: ['./account.css']
})
export class AccountComponent implements OnInit {
  private router = inject(Router);
  public auth = inject(ViewerAuthService);

  loading = signal(false);
  user = computed(() => this.auth.user());

  ngOnInit(): void {
    if (!this.auth.isLoggedIn()) {
      return;
    }

    this.loading.set(true);
    this.auth.me().subscribe({
      next: () => this.loading.set(false),
      error: () => this.loading.set(false)
    });
  }

  logout() {
    this.auth.logout();
    this.router.navigateByUrl('/');
  }
}

