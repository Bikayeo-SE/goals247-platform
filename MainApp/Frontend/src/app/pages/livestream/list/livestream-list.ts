import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { LivestreamService, LivestreamRoom } from '../../../services/livestream.service';
import { TranslatePipe } from '../../../pipes/translate.pipe';
import { HttpErrorResponse } from '@angular/common/http';

@Component({
  selector: 'app-livestream-list',
  standalone: true,
  imports: [CommonModule, RouterModule, TranslatePipe],
  templateUrl: './livestream-list.html',
  styleUrls: ['./livestream-list.css']
})
export class LivestreamListComponent implements OnInit, OnDestroy {
  private livestreamService = inject(LivestreamService);
  
  rooms = signal<LivestreamRoom[]>([]);
  loading = signal<boolean>(true);
  error = signal<string | null>(null);
  private signalRUnsubscribe: (() => void) | null = null;

  ngOnInit(): void {
    this.loadRooms();
    this.signalRUnsubscribe = this.livestreamService.initSignalR((liveRooms) => {
      const onlyLive = (liveRooms || []).filter((r) => !!r?.isActive);
      this.rooms.set(onlyLive);
      this.loading.set(false);
      this.error.set(null);
    });
  }

  ngOnDestroy(): void {
    if (this.signalRUnsubscribe) {
      this.signalRUnsubscribe();
      this.signalRUnsubscribe = null;
    }
  }

  loadRooms(): void {
    this.loading.set(true);
    this.error.set(null);
    this.livestreamService.getRooms().subscribe({
      next: (data) => {
        const onlyLive = (data || []).filter((r) => !!r?.isActive);
        this.rooms.set(onlyLive);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to load the livestream list:', err);
        if (err instanceof HttpErrorResponse && err.status === 403) {
          this.error.set('common.forbidden');
        } else {
          this.error.set('livestream.error_load_rooms');
        }
        this.loading.set(false);
      }
    });
  }
}
