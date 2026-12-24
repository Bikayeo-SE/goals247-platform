import { Injectable, signal, inject, computed, PLATFORM_ID } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { Router } from '@angular/router';
import { LivestreamRoom } from './livestream.service';
import { LivestreamService } from './livestream.service';

declare global {
  interface Window {
    __MAINAPP_CONFIG__?: {
      oracleRefreshIntervalMs?: string;
      p2pTrackerHost?: string;
      p2pStunHost?: string;
    };
  }
}

@Injectable({
  providedIn: 'root'
})
export class LivestreamStateService {
  private readonly platformId = inject(PLATFORM_ID);
  private readonly isBrowser = isPlatformBrowser(this.platformId);

  public activeRoom = signal<LivestreamRoom | null>(null);
  public pipLevel = signal<0 | 1 | 2>(0);
  public isPip = computed(() => this.pipLevel() > 0);
  public videoElement: HTMLVideoElement | null = null;
  private flvPlayer: any | null = null;
  private hlsPlayer: any | null = null;
  private flvjs: any | null = null;
  private router = inject(Router);
  private livestreamService = inject(LivestreamService);

  constructor() {
    if (!this.isBrowser || typeof document === 'undefined') {
      this.videoElement = null;
      return;
    }

    const el = document.createElement('video');
    el.controls = true;
    el.autoplay = true;
    el.playsInline = true;
    el.setAttribute('playsinline', 'true');
    el.setAttribute('webkit-playsinline', 'true');
    el.muted = true;
    el.className = 'w-full h-full object-cover';
    el.style.maxHeight = '600px';
    this.videoElement = el;
  }

  async play(room: LivestreamRoom) {
    if (!this.isBrowser || !this.videoElement) {
      return;
    }

    const video = this.videoElement;
    const previousRoomId = this.activeRoom()?.id || null;
    if (previousRoomId === room.id) {
      // Already playing this room, just ensure it's not in PiP
      this.pipLevel.set(0);
      return;
    }

    this.destroyPlayer();
    this.activeRoom.set(room);
    this.pipLevel.set(0);
    if (previousRoomId) {
      this.livestreamService.leaveRoom(previousRoomId);
    }
    this.livestreamService.joinRoom(room.id);

    const hlsUrl = this.getHlsUrl(room.play_url);
    const canPlayHls =
      video.canPlayType('application/vnd.apple.mpegurl') !== '' ||
      video.canPlayType('application/x-mpegURL') !== '';

    const mod = await import('hls.js');
    const HlsCtor = (mod as any).default ?? mod;
    if (HlsCtor?.isSupported?.()) {
      const p2pMod = await import('p2p-media-loader-hlsjs');
      const HlsJsP2PEngine = (p2pMod as any).HlsJsP2PEngine;
      const HlsWithP2P = HlsJsP2PEngine?.injectMixin ? HlsJsP2PEngine.injectMixin(HlsCtor) : HlsCtor;
      const p2pPlayer = HlsJsP2PEngine ? new HlsWithP2P({ p2p: this.getP2PEngineConfig() }) : new HlsWithP2P();
      p2pPlayer.attachMedia(video);
      p2pPlayer.on(HlsCtor.Events.MEDIA_ATTACHED, () => {
        p2pPlayer.loadSource(this.normalizePlayUrl(hlsUrl));
      });
      p2pPlayer.on(HlsCtor.Events.MANIFEST_PARSED, () => {
        video.play().catch(() => {});
      });
      p2pPlayer.on(HlsCtor.Events.ERROR, (_event: string, data: { fatal?: boolean }) => {
        if (data?.fatal) {
          p2pPlayer.destroy();
          this.hlsPlayer = null;
          void this.tryPlayFlv(room);
        }
      });
      this.hlsPlayer = p2pPlayer;
      return;
    }

    if (canPlayHls) {
      video.src = hlsUrl;
      video.play().catch(() => {});
      return;
    }

    void this.tryPlayFlv(room);
  }

  enterPip() {
    this.enterPipIcon();
  }

  enterPipMini() {
    if (this.activeRoom()) {
      this.pipLevel.set(1);
    }
  }

  enterPipIcon() {
    if (this.activeRoom()) {
      this.pipLevel.set(2);
    }
  }

  exitPip() {
    this.pipLevel.set(0);
  }

  exitPipAndNavigate() {
    const room = this.activeRoom();
    if (room) {
      this.pipLevel.set(0);
      this.router.navigate(['/livestream', room.id]);
    }
  }

  stop() {
    const roomId = this.activeRoom()?.id || null;
    if (roomId) {
      this.livestreamService.leaveRoom(roomId);
    }
    this.destroyPlayer();
    this.activeRoom.set(null);
    this.pipLevel.set(0);
  }

  private destroyPlayer() {
    if (!this.isBrowser || !this.videoElement) {
      this.hlsPlayer = null;
      this.flvPlayer = null;
      return;
    }

    if (this.hlsPlayer) {
      this.hlsPlayer.destroy();
      this.hlsPlayer = null;
    }
    if (this.flvPlayer) {
      this.flvPlayer.pause();
      this.flvPlayer.unload();
      this.flvPlayer.detachMediaElement();
      this.flvPlayer.destroy();
      this.flvPlayer = null;
    }
    this.videoElement.pause();
    this.videoElement.removeAttribute('src');
    this.videoElement.load();
  }

  private getHlsUrl(playUrl: string): string {
    if (!playUrl) return playUrl;
    return playUrl.replace(/\.flv(?=\?|$)/i, '.m3u8');
  }

  private normalizePlayUrl(url: string): string {
    if (!url) return url;
    // Proxy play URL through nginx /stream/ to avoid direct VPS access
    return url.replace(/^https?:\/\/[^\/]+/, '/stream');
  }

  private async loadFlvJs(): Promise<any> {
    if (this.flvjs) return this.flvjs;
    const mod = await import('flv.js');
    this.flvjs = (mod as any).default ?? mod;
    return this.flvjs;
  }

  private async tryPlayFlv(room: LivestreamRoom) {
    if (!this.isBrowser || !this.videoElement) return;

    const flvjs = await this.loadFlvJs();
    if (flvjs?.isSupported?.()) {
      this.flvPlayer = flvjs.createPlayer({
        type: 'flv',
        isLive: true,
        url: room.play_url,
        hasAudio: true,
        hasVideo: true,
      });
      this.flvPlayer.attachMediaElement(this.videoElement);
      this.flvPlayer.load();
      const playPromise = this.flvPlayer.play();
      if (playPromise !== undefined) {
        playPromise.catch(() => {});
      }
      this.flvPlayer.on(flvjs.Events.ERROR, (errType: any, errDetail: any) => {
        console.error('FLV Player Error:', errType, errDetail);
      });
      return;
    }
    this.videoElement.src = room.play_url;
    this.videoElement.play().catch(() => {});
  }

  private getP2PEngineConfig() {
    const cfg = typeof window !== 'undefined' ? window.__MAINAPP_CONFIG__ || {} : {};
    const trackerHost = cfg.p2pTrackerHost || '';
    const stunHost = cfg.p2pStunHost || '';
    return {
      core: {
        trackerAnnounce: trackerHost ? [`wss://${trackerHost}`] : undefined,
        rtcConfig: {
          iceServers: [
            { urls: stunHost ? `stun:${stunHost}` : 'stun:stun.l.google.com:19302' },
            { urls: 'stun:stun.l.google.com:19302' },
          ],
        },
      },
    };
  }
}
