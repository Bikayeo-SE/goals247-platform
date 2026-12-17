import { AfterViewInit, Component, Input, OnChanges, SimpleChanges, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { AdsenseService } from '../../services/adsense.service';

export type AdPlacement = 'header' | 'rail' | 'footer' | 'inContent';
export type AdSize = 'leaderboard' | 'banner' | 'mpu' | 'fluid';

@Component({
  selector: 'app-ad-slot',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './ad-slot.html',
  styleUrl: './ad-slot.css',
})
export class AdSlotComponent implements AfterViewInit, OnChanges {
  private adsense = inject(AdsenseService);

  @Input({ required: true }) placement!: AdPlacement;
  @Input() size: AdSize = 'fluid';
  @Input() minHeight?: number;
  @Input() label?: string;
  @Input() slotKey?: string;

  private pushed = false;

  get resolvedLabel(): string {
    return this.label || 'Advertisement';
  }

  get resolvedMinHeight(): number {
    if (typeof this.minHeight === 'number') return this.minHeight;

    // Reserve space to reduce CLS even before ad provider is integrated.
    if (this.placement === 'header') return this.size === 'leaderboard' ? 90 : 50;
    if (this.placement === 'footer') return this.size === 'leaderboard' ? 90 : 50;
    if (this.placement === 'rail') return this.size === 'mpu' ? 250 : 280;
    return 220; // inContent/fluid
  }

  get classes(): string[] {
    return [
      `ad-slot--${this.placement}`,
      `ad-slot--${this.size}`,
      ...(this.shouldRenderAdsense ? ['ad-slot--real'] : []),
    ];
  }

  get resolvedSlotKey(): string {
    return (this.slotKey || `${this.placement}_${this.size}`).trim();
  }

  get adsenseClient(): string | null {
    return this.adsense.client();
  }

  get adsenseSlot(): string | null {
    return this.adsense.slot(this.resolvedSlotKey);
  }

  get shouldRenderAdsense(): boolean {
    return this.adsense.isEnabled() && !!this.adsenseClient && !!this.adsenseSlot;
  }

  ngAfterViewInit(): void {
    this.tryPush();
  }

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['placement'] || changes['size'] || changes['slotKey']) {
      this.pushed = false;
      this.tryPush();
    }
  }

  private tryPush(): void {
    if (!this.shouldRenderAdsense) return;
    if (this.pushed) return;
    this.pushed = true;
    queueMicrotask(() => this.adsense.pushSafe());
  }
}
