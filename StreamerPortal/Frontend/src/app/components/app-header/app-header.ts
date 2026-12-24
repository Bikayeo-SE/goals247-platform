import { Component, Input, computed, inject, signal, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router, RouterModule } from '@angular/router';
import { TranslatePipe } from '../../pipes/translate.pipe';
import { TranslationService, Language } from '../../services/translation.service';
import { Api } from '../../services/api';

@Component({
  selector: 'app-header',
  standalone: true,
  imports: [CommonModule, RouterModule, TranslatePipe],
  templateUrl: './app-header.html',
  styleUrl: './app-header.scss',
})
export class AppHeader implements OnInit {
  @Input() role: 'Admin' | 'Streamer' | null = null;

  private router = inject(Router);
  private api = inject(Api);
  public translation = inject(TranslationService);
  public currentLang = computed(() => this.translation.currentLang());
  public avatarUrl = signal<string | null>(null);

  ngOnInit(): void {
    const cached = (localStorage.getItem('sp_avatar_url') || '').trim();
    this.avatarUrl.set(cached ? cached : null);

    const token = localStorage.getItem('sp_token');
    if (!token) {
      return;
    }

    this.api.getMe().subscribe({
      next: (me) => {
        const url = (me.avatarUrl || '').trim();
        this.avatarUrl.set(url ? url : null);
        localStorage.setItem('sp_avatar_url', url);
        localStorage.setItem('sp_avatar_updated_at', me.avatarUpdatedAt || '');
      },
      error: () => {},
    });
  }

  onLanguageChange(event: Event) {
    const select = event.target as HTMLSelectElement;
    const lang = select.value as Language;
    this.translation.setLanguage(lang);
  }

  onAvatarError() {
    this.avatarUrl.set(null);
    localStorage.setItem('sp_avatar_url', '');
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
