import { Component, OnInit, OnDestroy, ElementRef, ViewChild, inject, signal, AfterViewInit, HostListener } from '@angular/core';
import { CommonModule, DOCUMENT } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { Observable, Subscription, interval, of } from 'rxjs';
import { finalize } from 'rxjs/operators';
import { LivestreamService, LivestreamRoom } from '../../../services/livestream.service';
import { LivestreamStateService } from '../../../services/livestream-state.service';
import { TranslatePipe } from '../../../pipes/translate.pipe';
import { LiveCommentService, LiveComment } from '../../../services/live-comment.service';
import { ViewerAuthService } from '../../../services/viewer-auth.service';
import { SeoService } from '../../../services/seo.service';
import { TranslationService } from '../../../services/translation.service';

@Component({
  selector: 'app-livestream-detail',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule, TranslatePipe],
  templateUrl: './livestream-detail.html',
  styleUrls: ['./livestream-detail.css']
})
export class LivestreamDetailComponent implements OnInit, OnDestroy, AfterViewInit {
  @ViewChild('videoContainer', { static: false }) videoContainer!: ElementRef<HTMLDivElement>;
  @ViewChild('commentList', { static: false }) commentList!: ElementRef<HTMLDivElement>;
  @ViewChild('commentTextarea', { static: false }) commentTextarea!: ElementRef<HTMLTextAreaElement>;
  
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private livestreamService = inject(LivestreamService);
  private commentService = inject(LiveCommentService);
  public stateService = inject(LivestreamStateService);
  public authService = inject(ViewerAuthService);
  private seo = inject(SeoService);
  private translation = inject(TranslationService);
  private document = inject(DOCUMENT);
  
  room = signal<LivestreamRoom | null>(null);
  loading = signal<boolean>(true);
  error = signal<string | null>(null);
  comments = signal<LiveComment[]>([]);
  commentDraft = '';
  commentError = signal<string | null>(null);
  emojiOpen = signal<boolean>(false);
  emojiList: string[] = [
    '😀', '😁', '😂', '😅', '😊', '😍', '😘', '😎',
    '🥳', '😴', '😤', '😭', '😡', '🤔', '👍', '👎',
    '👏', '🙏', '🔥', '💯', '⚽', '🏆', '🎯', '✨',
    '❤️', '💚', '💙', '💛', '🎉', '🚀', '🤝', '🫶'
  ];
  
  public roomId: string | null = null;
  private isIntentionalClose = false;
  private commentUnsub: (() => void) | null = null;
  private meRefreshing = false;
  private lastMeRefreshAt = 0;
  private mePollSub: Subscription | null = null;
  private mePendingPollSub: Subscription | null = null;

  ngOnInit(): void {
    this.roomId = this.route.snapshot.paramMap.get('id');
    this.refreshMeIfNeeded().subscribe({ next: () => {}, error: (e) => this.handleMeError(e) });
    this.mePollSub = interval(5 * 60 * 1000).subscribe(() => {
      if (!this.authService.isLoggedIn()) return;
      if (typeof document !== 'undefined' && document.visibilityState !== 'visible') return;
      this.refreshMeIfNeeded(0).subscribe({ next: () => {}, error: (e) => this.handleMeError(e) });
    });
    this.mePendingPollSub = interval(15 * 1000).subscribe(() => {
      if (!this.authService.isLoggedIn()) return;
      if (typeof document !== 'undefined' && document.visibilityState !== 'visible') return;
      const current = this.authService.user();
      if (!current || current.isActive) return;
      this.refreshMeIfNeeded(0).subscribe({ next: () => {}, error: (e) => this.handleMeError(e) });
    });
    if (this.roomId) {
      // Check if we are already playing this room in PiP
      if (this.stateService.activeRoom()?.id === this.roomId) {
        this.room.set(this.stateService.activeRoom());
        this.stateService.exitPip();
        this.loading.set(false);
        this.initComments(this.roomId);
      } else {
        this.loadRoom(this.roomId);
      }
    } else {
      this.error.set('livestream.missing_room_id');
      this.loading.set(false);
    }
  }

  ngAfterViewInit(): void {
    this.attachVideoElement();
  }

  ngOnDestroy(): void {
    this.commentUnsub?.();
    this.mePollSub?.unsubscribe();
    this.mePollSub = null;
    this.mePendingPollSub?.unsubscribe();
    this.mePendingPollSub = null;
    // If the component is being destroyed and we haven't intentionally closed the stream,
    // and it's the current active room, enter PiP mode automatically
    if (!this.isIntentionalClose && this.stateService.activeRoom()?.id === this.roomId) {
      this.stateService.enterPipIcon();
    }
  }

  loadRoom(id: string): void {
    this.loading.set(true);
    this.error.set(null);
    this.livestreamService.getRoom(id).subscribe({
      next: (data) => {
        this.room.set(data);
        this.loading.set(false);
        this.stateService.play(data);
        setTimeout(() => this.attachVideoElement(), 0);
        this.initComments(data.id);
        this.updateSeoTags(data);
      },
      error: (err) => {
        console.error('Failed to load room details:', err);
        this.error.set('livestream.error_load_room');
        this.loading.set(false);
      }
    });
  }

  private updateSeoTags(room: LivestreamRoom) {
    if (!room) return;
    
    const title = room.homeTeam && room.awayTeam
      ? this.translation.translateFormat('seo.livestream.title_vs', { home: room.homeTeam, away: room.awayTeam, name: room.name })
      : this.translation.translateFormat('seo.livestream.title_single', { name: room.name });
    
    const description = room.homeTeam && room.awayTeam
      ? this.translation.translateFormat('seo.livestream.desc_vs', { home: room.homeTeam, away: room.awayTeam, name: room.name })
      : this.translation.translateFormat('seo.livestream.desc_single', { name: room.name });

    this.seo.setMetaTags({
      title,
      description,
      urlPath: this.router.url
    });

    // Set SportsEvent structured data for live stream
    const eventSchema: Record<string, unknown> = {
      "@context": "https://schema.org",
      "@type": "SportsEvent",
      name: room.homeTeam && room.awayTeam
        ? `${room.homeTeam} vs ${room.awayTeam}`
        : room.name,
      description,
      startDate: room.start_datetime,
      homeTeam: room.homeTeam ? {
        "@type": "SportsTeam",
        name: room.homeTeam
      } : undefined,
      awayTeam: room.awayTeam ? {
        "@type": "SportsTeam",
        name: room.awayTeam
      } : undefined,
      location: {
        "@type": "Place",
        name: "Online"
      },
      url: `https://goals247.net${this.router.url}`
    };

    this.seo.setStructuredData(eventSchema);
  }

  attachVideoElement() {
    const el = this.stateService.videoElement;
    if (this.videoContainer && el && this.stateService.activeRoom()?.id === this.roomId) {
      // Re-style video element for full view
      el.className = 'video-player';
      this.videoContainer.nativeElement.appendChild(el);
    }
  }

  enterNativePip() {
    if (typeof document === 'undefined') return;
    const el = this.stateService.videoElement;
    if (!el) return;
    if (document.pictureInPictureEnabled && !document.pictureInPictureElement) {
      el.requestPictureInPicture().catch(console.error);
    } else if (document.pictureInPictureElement) {
      document.exitPictureInPicture().catch(console.error);
    }
  }

  private initComments(roomId: string) {
    this.commentUnsub?.();
    this.comments.set([]);
    this.commentError.set(null);

    this.commentService.getRecent(roomId, 50).subscribe({
      next: (items) => {
        this.comments.set(items || []);
        setTimeout(() => this.scrollCommentsToBottom(true), 0);
      },
      error: () => {}
    });

    this.commentUnsub = this.commentService.init(roomId, (c) => {
      const current = this.comments();
      this.comments.set([...current, c]);
      setTimeout(() => this.scrollCommentsToBottom(false), 0);
    });
  }

  sendComment() {
    const roomId = this.roomId;
    if (!roomId) return;

    const user = this.authService.user();
    if (!user) {
      this.router.navigate(['/auth/login'], { queryParams: { returnUrl: `/livestream/${roomId}` } });
      return;
    }

    if (!user.isActive) {
      this.refreshMeIfNeeded(0).subscribe({
        next: () => {
          const refreshed = this.authService.user();
          if (!refreshed?.isActive) {
            this.commentError.set('comments.inactive_notice');
            return;
          }
          this.sendComment();
        },
        error: (err: unknown) => {
          if (err instanceof HttpErrorResponse && err.status === 401) {
            this.authService.logout();
            this.router.navigate(['/auth/login'], { queryParams: { returnUrl: `/livestream/${roomId}` } });
            return;
          }
          this.commentError.set('comments.inactive_notice');
        }
      });
      return;
    }

    const content = (this.commentDraft || '').trim();
    if (!content) return;

    this.commentError.set(null);
    this.commentDraft = '';

    this.commentService.send(roomId, content).catch((e: any) => {
      const msg = (e?.message || '').toString();
      if (msg.includes('Unauthorized')) {
        this.authService.logout();
        this.router.navigate(['/auth/login'], { queryParams: { returnUrl: `/livestream/${roomId}` } });
        return;
      }
      if (msg.includes('Inactive')) {
        this.commentError.set('comments.inactive_notice');
        return;
      }
      this.commentError.set('comments.error_send');
    });
  }

  onComposerKeydown(e: KeyboardEvent) {
    if (e.key !== 'Enter') return;
    if (e.shiftKey) return;
    e.preventDefault();
    this.sendComment();
  }

  insertEmoji() {
    this.pickEmoji('😀');
  }

  toggleEmoji() {
    if (!this.authService.user()?.isActive) return;
    this.emojiOpen.set(!this.emojiOpen());
  }

  pickEmoji(emoji: string) {
    if (!this.authService.user()?.isActive) return;
    this.commentDraft = `${this.commentDraft || ''}${emoji}`;
    this.emojiOpen.set(false);
    queueMicrotask(() => {
      this.commentTextarea?.nativeElement?.focus();
    });
  }

  @HostListener('document:click', ['$event'])
  onDocClick(event: MouseEvent) {
    if (!this.emojiOpen()) return;
    const target = event.target as HTMLElement | null;
    if (!target) return;
    const root = target.closest('.emoji-wrap');
    if (root) return;
    this.emojiOpen.set(false);
  }

  shareRoom() {
    const room = this.room();
    if (!room) return;
    if (typeof window === 'undefined') return;

    const roomUrl = `${window.location.origin}/livestream/${room.id}`;
    const text = room.homeTeam && room.awayTeam 
      ? `Watch ${room.homeTeam} vs ${room.awayTeam} live | ${room.name}`
      : `Watch ${room.name} live`;

    // Copy to clipboard
    if (typeof navigator !== 'undefined' && navigator.clipboard) {
      navigator.clipboard.writeText(roomUrl).then(() => {
        alert('Link copied to clipboard!');
      }).catch(() => {
        this.fallbackShare(roomUrl);
      });
    } else {
      this.fallbackShare(roomUrl);
    }
  }

  private fallbackShare(url: string) {
    const body = this.document?.body;
    if (!body) return;
    const el = this.document.createElement('input');
    el.value = url;
    body.appendChild(el);
    el.select();
    this.document.execCommand('copy');
    body.removeChild(el);
    alert('Link copied to clipboard!');
  }

  isSelf(userId: string): boolean {
    const me = this.authService.user();
    if (!me) return false;
    return me.id === userId;
  }

  logout() {
    this.authService.logout();
  }

  private scrollCommentsToBottom(force: boolean) {
    if (!this.commentList) return;
    const el = this.commentList.nativeElement;
    const distance = el.scrollHeight - el.scrollTop - el.clientHeight;
    if (!force && distance > 120) return;
    el.scrollTop = el.scrollHeight;
  }

  private refreshMeIfNeeded(minIntervalMs = 5000): Observable<unknown> {
    const now = Date.now();
    if (!this.authService.isLoggedIn()) return of(null);
    if (this.meRefreshing) return of(null);
    if (now - this.lastMeRefreshAt < minIntervalMs) return of(null);

    this.meRefreshing = true;
    this.lastMeRefreshAt = now;
    return this.authService.me().pipe(
      finalize(() => {
        this.meRefreshing = false;
      })
    );
  }

  private handleMeError(err: unknown) {
    if (err instanceof HttpErrorResponse && err.status === 401) {
      this.authService.logout();
    }
  }
}
