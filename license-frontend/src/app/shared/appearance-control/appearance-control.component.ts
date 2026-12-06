import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ThemeService } from '../../core/theme.service';

@Component({
  selector: 'license-appearance-control',
  standalone: true,
  imports: [FormsModule],
  template: `
    <details class="appearance-control">
      <summary aria-label="Appearance settings" title="Appearance settings">
        <svg
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          stroke-linecap="round"
          stroke-linejoin="round"
          stroke-width="1.8"
          aria-hidden="true"
        >
          <path d="M12 3.5a8.5 8.5 0 0 0 0 17V3.5Z" fill="currentColor" stroke="none"></path>
          <circle cx="12" cy="12" r="8.5"></circle>
          <path d="M12 3.5v17"></path>
        </svg>
      </summary>
      <div class="theme-controls">
        <p>Appearance</p>
        <label>
          <span>Color mode</span>
          <select
            [ngModel]="theme.mode()"
            aria-label="Color mode"
            (ngModelChange)="setMode($event)"
          >
            <option value="light">Light</option>
            <option value="dark">Dark</option>
            <option value="system">System</option>
          </select>
        </label>
        <label>
          <span>Theme color</span>
          <select
            [ngModel]="theme.color()"
            aria-label="Theme color"
            (ngModelChange)="setColor($event)"
          >
            @for (color of theme.colors; track color.id) {
              <option [value]="color.id">{{ color.label }}</option>
            }
          </select>
        </label>
      </div>
    </details>
  `,
  styleUrl: './appearance-control.component.css',
})
export class AppearanceControlComponent {
  readonly theme = inject(ThemeService);

  setMode(value: string): void {
    if (value === 'light' || value === 'dark' || value === 'system') {
      this.theme.setMode(value);
    }
  }

  setColor(value: string): void {
    const color = this.theme.colors.find(option => option.id === value);
    if (color) this.theme.setColor(color.id);
  }
}
