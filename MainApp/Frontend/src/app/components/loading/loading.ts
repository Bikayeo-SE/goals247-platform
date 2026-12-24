import { Component, Input } from '@angular/core';

@Component({
  selector: 'app-loading',
  templateUrl: './loading.html',
  styleUrl: './loading.css',
  standalone: true
})
export class LoadingComponent {
  @Input() message = 'Loading data...';
}