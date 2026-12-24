import { Component, ElementRef, HostListener, ViewChild, computed, effect, inject, signal } from '@angular/core';
import { CommonModule, DOCUMENT } from '@angular/common';
import { Router } from '@angular/router';
import { GlobalSearchService, GlobalSearchItem } from '../../services/global-search.service';
import { TranslatePipe } from '../../pipes/translate.pipe';

@Component({
  selector: 'app-global-search',
  standalone: true,
  imports: [CommonModule, TranslatePipe],
  templateUrl: './global-search.html',
  styleUrl: './global-search.css',
})
export class GlobalSearchComponent {
  private router = inject(Router);
  public search = inject(GlobalSearchService);
  private readonly document = inject(DOCUMENT);

  @ViewChild('input') inputRef?: ElementRef<HTMLInputElement>;
  @ViewChild('panel') panelRef?: ElementRef<HTMLElement>;

  public activeIndex = signal(0);
  private lastFocusedEl: HTMLElement | null = null;
  private wasOpen = false;

  public grouped = computed(() => {
    const items = this.search.results();
    const by = new Map<string, GlobalSearchItem[]>();
    for (const it of items) {
      const key = it.group;
      by.set(key, [...(by.get(key) ?? []), it]);
    }
    return by;
  });

  public flat = computed(() => this.search.results());

  public hasResults = computed(() => this.flat().length > 0);

  public activeDescendantId = computed(() => {
    if (!this.search.open()) return null;
    const items = this.flat();
    if (items.length === 0) return null;
    return this.optionId(this.activeIndex());
  });

  constructor() {
    effect(() => {
      const open = this.search.open();

      if (typeof window === 'undefined') {
        this.wasOpen = open;
        return;
      }

      if (open) {
        // Capture focus so we can restore it when the dialog closes.
        if (!this.wasOpen) {
          this.lastFocusedEl = this.document.activeElement as HTMLElement | null;
        }
        this.activeIndex.set(0);
        queueMicrotask(() => this.inputRef?.nativeElement?.focus());
      } else if (this.wasOpen) {
        // Restore focus to the element that opened the dialog (usually the header search button).
        queueMicrotask(() => this.lastFocusedEl?.focus?.());
      }

      this.wasOpen = open;
    });
  }

  public onBackdropClick(ev: MouseEvent) {
    if ((ev.target as HTMLElement)?.closest?.('.gs-panel')) return;
    this.search.closeSearch();
  }

  public onInput(ev: Event) {
    const v = (ev.target as HTMLInputElement).value;
    this.search.setQuery(v);
    this.activeIndex.set(0);
  }

  public select(item: GlobalSearchItem) {
    this.search.closeSearch();
    if (item.route) this.router.navigate(item.route);
  }

  public optionId(index: number): string {
    return `gs-opt-${index}`;
  }

  private getFocusableInPanel(): HTMLElement[] {
    const root = this.panelRef?.nativeElement;
    if (!root) return [];
    const nodes = root.querySelectorAll<HTMLElement>(
      'button,[href],input,select,textarea,[tabindex]:not([tabindex="-1"])'
    );
    return Array.from(nodes).filter(el => !el.hasAttribute('disabled') && el.tabIndex !== -1);
  }

  @HostListener('document:keydown', ['$event'])
  public onKeydown(ev: KeyboardEvent) {
    if (typeof window === 'undefined') return;
    if (!this.search.open()) return;

    if (ev.key === 'Escape') {
      ev.preventDefault();
      this.search.closeSearch();
      return;
    }

    if (ev.key === 'Tab') {
      const focusables = this.getFocusableInPanel();
      if (focusables.length === 0) return;
      const first = focusables[0];
      const last = focusables[focusables.length - 1];
      const active = this.document.activeElement as HTMLElement | null;

      if (ev.shiftKey) {
        if (active === first || !active) {
          ev.preventDefault();
          last.focus();
        }
      } else {
        if (active === last) {
          ev.preventDefault();
          first.focus();
        }
      }
      return;
    }

    const items = this.flat();
    if (items.length === 0) return;

    if (ev.key === 'ArrowDown') {
      ev.preventDefault();
      this.activeIndex.set(Math.min(items.length - 1, this.activeIndex() + 1));
    } else if (ev.key === 'ArrowUp') {
      ev.preventDefault();
      this.activeIndex.set(Math.max(0, this.activeIndex() - 1));
    } else if (ev.key === 'Enter') {
      ev.preventDefault();
      this.select(items[this.activeIndex()]);
    }
  }
}
