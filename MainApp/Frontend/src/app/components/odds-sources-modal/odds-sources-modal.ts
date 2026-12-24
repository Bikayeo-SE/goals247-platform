import { CommonModule, DOCUMENT } from '@angular/common';
import {
  Component,
  ElementRef,
  EventEmitter,
  HostListener,
  Input,
  OnChanges,
  Output,
  SimpleChanges,
  ViewChild,
  inject
} from '@angular/core';
import { TranslatePipe } from '../../pipes/translate.pipe';

export interface OddsSourceOffer {
  bookmaker: string;
  odd: number | null;
  oddRaw: string;
}

@Component({
  selector: 'app-odds-sources-modal',
  standalone: true,
  imports: [CommonModule, TranslatePipe],
  template: `
    <div
      *ngIf="open"
      class="fixed inset-0 z-[100] bg-black/55 backdrop-blur-sm flex items-center justify-center p-4"
      (click)="onBackdropClick()"
      role="dialog"
      aria-modal="true"
    >
      <div
        class="w-full max-w-xl rounded-2xl bg-surface/95 border border-ink/10 shadow-[var(--shadow)] overflow-hidden backdrop-blur-xl animate-fade-in-up"
        (click)="$event.stopPropagation()"
      >
        <div class="px-5 py-4 border-b border-ink/10 bg-gradient-to-b from-ink/[0.06] to-transparent flex items-start justify-between gap-4">
          <div class="min-w-0">
            <div class="text-[10px] tracking-widest uppercase text-ink/55 font-bold">
              {{ 'match.odds.sources_title' | translate }}
            </div>
            <div class="mt-1 text-base font-bold text-ink leading-tight line-clamp-2">
              {{ betTitle || ('common.unknown' | translate) }}
            </div>
            <div class="mt-1 text-xs text-ink/60 tracking-wide line-clamp-2">
              {{ valueTitle }}
            </div>
          </div>

          <button
            #closeBtn
            type="button"
            class="shrink-0 w-10 h-10 rounded-xl border border-ink/10 bg-canvas/60 hover:bg-brand/25 transition-colors text-ink/70 hover:text-ink focus-ring"
            (click)="close.emit()"
            [attr.aria-label]="'match.odds.close' | translate"
          >
            ✕
          </button>
        </div>

        <div class="p-5 max-h-[70vh] overflow-auto">
          <div *ngIf="offers.length === 0" class="py-10 text-center text-ink/45 text-sm tracking-widest uppercase">
            {{ 'common.na' | translate }}
          </div>

          <div *ngIf="offers.length > 0" class="space-y-2">
            <div
              *ngFor="let o of offers; let i = index"
              class="flex items-center justify-between gap-4 px-4 py-3 rounded-xl border border-ink/10 bg-canvas/60 hover:bg-brand/25 transition-colors"
              [ngClass]="{
                '!border-live/40 !bg-live/[0.12]': bestOddRaw && o.oddRaw === bestOddRaw && i === 0
              }"
            >
              <div class="min-w-0 flex items-center gap-3">
                <div class="w-9 h-9 rounded-xl bg-gradient-to-br from-ink/10 to-ink/5 border border-ink/10 flex items-center justify-center text-[11px] font-bold tracking-widest text-ink/80">
                  {{ monogram(o.bookmaker) }}
                </div>
                <div class="min-w-0">
                  <div class="text-sm font-bold text-ink truncate">{{ o.bookmaker || '-' }}</div>
                  <div *ngIf="bestOddRaw && o.oddRaw === bestOddRaw && i === 0" class="mt-0.5 inline-flex items-center gap-2">
                    <span class="px-2 py-1 rounded-full bg-live/15 border border-live/25 text-[9px] tracking-widest uppercase font-bold text-live">
                      {{ 'match.odds.best' | translate }}
                    </span>
                  </div>
                </div>
              </div>
              <div class="shrink-0 text-right">
                <div class="text-xl font-score font-bold text-live tabular-nums">{{ o.oddRaw || '-' }}</div>
              </div>
            </div>
          </div>
        </div>

        <div class="px-5 py-4 border-t border-ink/10 bg-gradient-to-t from-ink/[0.06] to-transparent flex items-center justify-between gap-4">
          <div class="text-[10px] tracking-widest uppercase text-ink/45">
            {{ 'match.odds.sorted_best' | translate }}
          </div>
          <button
            type="button"
            class="px-4 py-2 rounded-full bg-ink text-brand text-xs font-bold tracking-widest uppercase hover:bg-ink/90 transition-colors focus-ring"
            (click)="close.emit()"
          >
            {{ 'match.odds.close' | translate }}
          </button>
        </div>
      </div>
    </div>
  `
})
export class OddsSourcesModalComponent implements OnChanges {
  private readonly document = inject(DOCUMENT);

  @Input({ required: true }) open = false;
  @Input() betTitle = '';
  @Input() valueTitle = '';
  @Input() offers: OddsSourceOffer[] = [];
  @Input() bestOddRaw: string | null = null;

  @Output() close = new EventEmitter<void>();

  @ViewChild('closeBtn') closeBtn?: ElementRef<HTMLButtonElement>;

  private lastActive: HTMLElement | null = null;

  ngOnChanges(changes: SimpleChanges): void {
    if ('open' in changes) {
      if (this.open) {
        this.lastActive = this.document?.activeElement as HTMLElement | null;
        setTimeout(() => this.closeBtn?.nativeElement?.focus(), 0);
      } else {
        // best-effort focus restore
        setTimeout(() => this.lastActive?.focus?.(), 0);
      }
    }
  }

  @HostListener('document:keydown', ['$event'])
  onKeydown(ev: KeyboardEvent) {
    if (!this.open) return;
    if (ev.key === 'Escape') {
      ev.preventDefault();
      this.close.emit();
    }
  }

  onBackdropClick() {
    this.close.emit();
  }

  monogram(name: string): string {
    const s = (name || '').trim();
    if (!s) return '—';
    const parts = s.split(/\s+/).filter(Boolean);
    const a = parts[0]?.[0] ?? '';
    const b = (parts.length > 1 ? parts[1]?.[0] : parts[0]?.[1]) ?? '';
    return (a + b).toUpperCase();
  }
}
