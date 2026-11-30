import { Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { PosThemeService } from './core/pos-theme.service';

@Component({
  selector: 'pos-root',
  imports: [RouterOutlet],
  template: '<router-outlet />',
})
export class PosApp {
  readonly theme = inject(PosThemeService);
}
