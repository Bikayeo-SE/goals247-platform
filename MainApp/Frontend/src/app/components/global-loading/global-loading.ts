import { Component, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { GlobalLoadingService } from '../../services/global-loading.service';

@Component({
  selector: 'app-global-loading',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="global-loading-overlay" *ngIf="loadingService.isLoading()">
      <!-- Blur backdrop -->
      <div class="overlay-backdrop"></div>
      
      <!-- Central loading box -->
      <div class="loading-box">
        <!-- Logo or Center Element -->
        <div class="logo-pulse">
          <svg class="w-7 h-7 text-obsidian" xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" fill="none" aria-hidden="true">
            <circle cx="32" cy="32" r="22" stroke="currentColor" stroke-width="4"/>
            <path
              d="M32 22.2l7.3 5.3-2.8 8.6h-9l-2.8-8.6L32 22.2z"
              fill="currentColor"
              fill-opacity="0.12"
              stroke="currentColor"
              stroke-width="2.5"
              stroke-linejoin="round"
            />
            <path d="M32 22.2v-8.2" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"/>
            <path d="M39.3 27.5l7.4-2.4" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"/>
            <path d="M36.5 36.1l4.6 6.6" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"/>
            <path d="M27.5 36.1l-4.6 6.6" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"/>
            <path d="M24.7 27.5l-7.4-2.4" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"/>
          </svg>
        </div>
        
        <!-- Rotating rings -->
        <div class="ring-container">
          <div class="ring ring-1"></div>
          <div class="ring ring-2"></div>
        </div>
        
        <!-- Loading Text -->
        <div class="loading-text">
          <span class="tracking-widest uppercase text-xs font-bold text-ink/70">Loading...</span>
        </div>
      </div>
    </div>

    <!-- Top Loading Bar -->
    <div class="top-loading-bar" [class.active]="loadingService.isLoading()"></div>
  `,
  styles: [`
    .global-loading-overlay {
      position: fixed;
      inset: 0;
      z-index: 9999;
      display: flex;
      align-items: center;
      justify-content: center;
      pointer-events: none; /* Let user interact behind if they want, or block them by removing this */
    }

    .overlay-backdrop {
      position: absolute;
      inset: 0;
      background: rgba(247, 246, 242, 0.82);
      backdrop-filter: blur(4px);
      -webkit-backdrop-filter: blur(4px);
      animation: fadeIn 0.3s ease-out;
      pointer-events: auto; /* Block interactions */
    }

    .loading-box {
      position: relative;
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      z-index: 10000;
      animation: scaleUp 0.4s cubic-bezier(0.175, 0.885, 0.32, 1.275);
    }

    .logo-pulse {
      width: 3.5rem;
      height: 3.5rem;
      background: rgb(var(--c-live));
      border-radius: 0.75rem;
      display: flex;
      align-items: center;
      justify-content: center;
      position: relative;
      z-index: 2;
      box-shadow: 0 0 20px rgba(22, 163, 74, 0.25);
      animation: pulseLogo 1.5s infinite alternate;
    }

    .ring-container {
      position: absolute;
      top: 50%;
      left: 50%;
      transform: translate(-50%, -50%);
      width: 8rem;
      height: 8rem;
    }

    .ring {
      position: absolute;
      inset: 0;
      border-radius: 50%;
      border: 2px solid transparent;
    }

    .ring-1 {
      border-top-color: rgb(var(--c-live));
      border-bottom-color: rgb(var(--c-live));
      animation: spinRing1 1.2s cubic-bezier(0.68, -0.55, 0.265, 1.55) infinite;
    }

    .ring-2 {
      border-left-color: rgb(var(--c-danger));
      border-right-color: rgb(var(--c-danger));
      width: 6rem;
      height: 6rem;
      top: 1rem;
      left: 1rem;
      animation: spinRing2 1.5s cubic-bezier(0.68, -0.55, 0.265, 1.55) infinite reverse;
    }

    .loading-text {
      margin-top: 4rem;
      text-align: center;
      animation: fadeInOut 2s infinite;
    }

    .top-loading-bar {
      position: fixed;
      top: 0;
      left: 0;
      height: 3px;
      background: linear-gradient(90deg, rgb(var(--c-live)), rgb(var(--c-danger)), rgb(var(--c-live)));
      background-size: 200% 100%;
      z-index: 10000;
      width: 0%;
      opacity: 0;
      transition: width 0.3s ease, opacity 0.3s ease;
      box-shadow: 0 0 10px rgba(22, 163, 74, 0.25);
      pointer-events: none;
    }

    .top-loading-bar.active {
      opacity: 1;
      animation: loadBar 2s infinite ease-in-out, gradientShift 2s infinite linear;
    }

    @keyframes loadBar {
      0% { width: 0%; left: 0; }
      50% { width: 100%; left: 0; }
      100% { width: 100%; left: 100%; }
    }

    @keyframes gradientShift {
      0% { background-position: 100% 0; }
      100% { background-position: -100% 0; }
    }

    @keyframes spinRing1 {
      0% { transform: rotate(0deg); }
      100% { transform: rotate(360deg); }
    }

    @keyframes spinRing2 {
      0% { transform: rotate(0deg); }
      100% { transform: rotate(360deg); }
    }

    @keyframes pulseLogo {
      0% { transform: scale(0.95); box-shadow: 0 0 10px rgba(22, 163, 74, 0.18); }
      100% { transform: scale(1.05); box-shadow: 0 0 25px rgba(22, 163, 74, 0.32); }
    }

    @keyframes scaleUp {
      0% { transform: scale(0.8); opacity: 0; }
      100% { transform: scale(1); opacity: 1; }
    }

    @keyframes fadeIn {
      0% { opacity: 0; }
      100% { opacity: 1; }
    }

    @keyframes fadeInOut {
      0%, 100% { opacity: 0.5; }
      50% { opacity: 1; }
    }
  `]
})
export class GlobalLoadingComponent {
  public loadingService = inject(GlobalLoadingService);
}
