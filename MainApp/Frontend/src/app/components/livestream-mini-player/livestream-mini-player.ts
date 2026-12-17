import { Component, ElementRef, ViewChild, inject, effect, AfterViewInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { LivestreamStateService } from '../../services/livestream-state.service';

@Component({
  selector: 'app-livestream-mini-player',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div *ngIf="stateService.pipLevel() > 0">
      <div *ngIf="stateService.pipLevel() === 1" class="mini-player-container shadow-2xl">
        <div class="mini-player-header">
          <span class="truncate text-sm font-bold">{{ stateService.activeRoom()?.nickname || 'Livestream' }}</span>
          <div class="flex gap-2">
            <button (click)="collapseToIcon()" class="text-ink/70 hover:text-ink" title="Collapse">
              <svg class="w-4 h-4" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M8 12h8"></path></svg>
            </button>
            <button (click)="expand()" class="text-ink/70 hover:text-live" title="Back to detail">
              <svg class="w-4 h-4" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M4 8V4m0 0h4M4 4l5 5m11-1V4m0 0h-4m4 0l-5 5M4 16v4m0 0h4m-4 0l5-5m11 5l-5-5m5 5v-4m0 4h-4"></path></svg>
            </button>
            <button (click)="close()" class="text-ink/70 hover:text-danger" title="Close stream">
              <svg class="w-4 h-4" fill="none" stroke="currentColor" viewBox="0 0 24 24"><path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M6 18L18 6M6 6l12 12"></path></svg>
            </button>
          </div>
        </div>
        <div class="video-wrapper" #miniVideoContainer></div>
      </div>

      <div *ngIf="stateService.pipLevel() === 2" class="pip-icon-container">
        <button class="pip-icon-btn" type="button" (click)="openMini()" title="Open mini player">
          <span class="pip-live-dot"></span>
          <svg class="pip-icon-svg" viewBox="0 0 24 24" fill="none" stroke="currentColor">
            <path stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" d="M8 10h8M8 14h5M21 12a8 8 0 0 1-8 8H7l-4 3v-6a8 8 0 0 1-1-5 9 9 0 0 1 19 0Z"/>
          </svg>
        </button>
        <button class="pip-icon-close" type="button" (click)="close()" title="Close stream">
          <svg class="pip-icon-close-svg" viewBox="0 0 24 24" fill="none" stroke="currentColor">
            <path stroke-width="2" stroke-linecap="round" stroke-linejoin="round" d="M6 18 18 6M6 6l12 12"/>
          </svg>
        </button>
        <div class="hidden-video-host" #hiddenVideoHost></div>
      </div>
    </div>
  `,
  styles: [`
    .mini-player-container {
      position: fixed;
      bottom: 24px;
      right: 24px;
      width: 320px;
      background: rgb(var(--c-surface) / 0.92);
      border: 1px solid rgb(var(--c-ink) / 0.14);
      border-radius: 12px;
      overflow: hidden;
      z-index: 9999;
      display: flex;
      flex-direction: column;
      box-shadow: 0 20px 40px rgb(var(--c-ink) / 0.18);
      animation: slideIn 0.22s ease-out;
    }
    .mini-player-header {
      display: flex;
      justify-content: space-between;
      align-items: center;
      padding: 8px 12px;
      background: linear-gradient(90deg, rgb(var(--c-brand) / 0.85), rgb(var(--c-surface) / 0.85));
      color: rgb(var(--c-ink));
      border-bottom: 1px solid rgb(var(--c-ink) / 0.10);
    }
    .video-wrapper {
      width: 100%;
      aspect-ratio: 16/9;
      background: rgb(var(--c-ink));
      position: relative;
    }
    .pip-icon-container {
      position: fixed;
      bottom: 24px;
      right: 24px;
      z-index: 9999;
      width: 56px;
      height: 56px;
      animation: popIn 0.18s ease-out;
    }
    .pip-icon-btn {
      width: 56px;
      height: 56px;
      border-radius: 18px;
      display: flex;
      align-items: center;
      justify-content: center;
      background: radial-gradient(140% 120% at 20% 10%, rgb(var(--c-live) / 0.12), rgb(var(--c-surface) / 0.95));
      border: 1px solid rgb(var(--c-ink) / 0.14);
      color: rgb(var(--c-ink) / 0.82);
      cursor: pointer;
      box-shadow: 0 20px 55px rgb(var(--c-ink) / 0.20);
      position: relative;
      transition: transform 0.15s ease, border-color 0.15s ease, background 0.15s ease;
    }
    .pip-icon-btn:hover {
      transform: translateY(-1px);
      border-color: rgb(var(--c-live) / 0.40);
    }
    .pip-icon-svg {
      width: 26px;
      height: 26px;
    }
    .pip-live-dot {
      position: absolute;
      top: 10px;
      right: 10px;
      width: 9px;
      height: 9px;
      border-radius: 999px;
      background: rgb(var(--c-danger));
      box-shadow: 0 0 0 4px rgb(var(--c-danger) / 0.18);
    }
    .pip-icon-close {
      position: absolute;
      top: -8px;
      right: -8px;
      width: 26px;
      height: 26px;
      border-radius: 999px;
      background: rgb(var(--c-surface) / 0.92);
      border: 1px solid rgb(var(--c-ink) / 0.16);
      color: rgb(var(--c-ink) / 0.72);
      cursor: pointer;
      display: flex;
      align-items: center;
      justify-content: center;
    }
    .pip-icon-close:hover {
      border-color: rgb(var(--c-danger) / 0.35);
      color: rgb(var(--c-danger));
    }
    .pip-icon-close-svg {
      width: 14px;
      height: 14px;
    }
    .hidden-video-host {
      position: absolute;
      width: 1px;
      height: 1px;
      left: 0;
      bottom: 0;
      opacity: 0;
      pointer-events: none;
      overflow: hidden;
    }
    /* Hide native controls in PiP mode to save space, user can click to expand */
    ::ng-deep .mini-player-container video::-webkit-media-controls {
      display: none !important;
    }
    @keyframes slideIn {
      from { transform: translateY(20px); opacity: 0; }
      to { transform: translateY(0); opacity: 1; }
    }
    @keyframes popIn {
      from { transform: translateY(14px) scale(0.92); opacity: 0; }
      to { transform: translateY(0) scale(1); opacity: 1; }
    }
  `]
})
export class LivestreamMiniPlayerComponent implements AfterViewInit {
  @ViewChild('miniVideoContainer') miniVideoContainer!: ElementRef<HTMLDivElement>;
  @ViewChild('hiddenVideoHost') hiddenVideoHost!: ElementRef<HTMLDivElement>;
  stateService = inject(LivestreamStateService);

  constructor() {
    effect(() => {
      const level = this.stateService.pipLevel();
      if (level <= 0) return;
      setTimeout(() => this.attachVideo(level), 0);
    });
  }

  ngAfterViewInit() {
    const level = this.stateService.pipLevel();
    if (level > 0) {
      this.attachVideo(level);
    }
  }

  openMini() {
    this.stateService.enterPipMini();
  }

  collapseToIcon() {
    this.stateService.enterPipIcon();
  }

  expand() {
    this.stateService.exitPipAndNavigate();
  }

  close() {
    this.stateService.stop();
  }

  private attachVideo(level: 0 | 1 | 2) {
    if (level <= 0) return;
    const el = this.stateService.videoElement;
    if (!el) return;
    if (level === 1 && this.miniVideoContainer) {
      el.className = 'w-full h-full object-cover';
      this.miniVideoContainer.nativeElement.appendChild(el);
      return;
    }

    if (level === 2 && this.hiddenVideoHost) {
      el.className = 'w-full h-full object-cover';
      this.hiddenVideoHost.nativeElement.appendChild(el);
    }
  }
}
