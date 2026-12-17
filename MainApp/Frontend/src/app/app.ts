import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { HeaderComponent } from './components/header/header';
import { GlobalLoadingComponent } from './components/global-loading/global-loading';
import { LivestreamMiniPlayerComponent } from './components/livestream-mini-player/livestream-mini-player';
import { GlobalSearchComponent } from './components/global-search/global-search';
import { LiveMatchesStripComponent } from './components/live-matches-strip/live-matches-strip';
import { TrackingService } from './services/tracking.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, HeaderComponent, GlobalLoadingComponent, LivestreamMiniPlayerComponent, GlobalSearchComponent, LiveMatchesStripComponent],
  templateUrl: './app.html',
  styleUrl: './app.css'
})
export class App implements OnInit {
  private readonly trackingService = inject(TrackingService);
  protected readonly title = signal('Frontend');

  ngOnInit(): void {
    this.trackingService.start();
  }
}
