import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { LivestreamService, LivestreamRoom } from '../../../services/livestream.service';

@Component({
  selector: 'app-livestream-guide',
  standalone: true,
  imports: [CommonModule, RouterModule, FormsModule],
  templateUrl: './livestream-guide.html',
  styleUrls: ['./livestream-guide.css']
})
export class LivestreamGuideComponent implements OnInit {
  private livestreamService = inject(LivestreamService);
  
  newRoomName = '';
  createdRoom = signal<LivestreamRoom | null>(null);
  loading = signal<boolean>(false);
  error = signal<string | null>(null);

  ngOnInit(): void {}

  createRoom(): void {
    if (!this.newRoomName.trim()) {
      this.error.set('Please enter a room name.');
      return;
    }
    
    this.loading.set(true);
    this.error.set(null);
    
    this.livestreamService.createRoom(this.newRoomName).subscribe({
      next: (room) => {
        this.createdRoom.set(room);
        this.newRoomName = '';
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to create room:', err);
        this.error.set('Could not create the livestream room.');
        this.loading.set(false);
      }
    });
  }

  copyToClipboard(text: string): void {
    if (typeof navigator === 'undefined' || !navigator.clipboard) {
      return;
    }

    navigator.clipboard.writeText(text).then(() => {
      alert('Copied!');
    }).catch(err => {
      console.error('Copy failed:', err);
    });
  }
}
