import { HttpClient } from '@angular/common/http';
import { Component, inject } from '@angular/core';
import { catchError, of } from 'rxjs';

interface AppConfig {
  mainAppUrl?: string;
  posAppUrl?: string;
  commerceAppUrl?: string;
  licenseAppUrl?: string;
}

@Component({
  selector: 'license-app-switcher',
  standalone: true,
  template: `
    <details class="app-switcher">
      <summary aria-label="Switch application" title="Switch application">
        <svg viewBox="0 0 24 24" aria-hidden="true">
          <circle cx="5" cy="5" r="1.5" />
          <circle cx="12" cy="5" r="1.5" />
          <circle cx="19" cy="5" r="1.5" />
          <circle cx="5" cy="12" r="1.5" />
          <circle cx="12" cy="12" r="1.5" />
          <circle cx="19" cy="12" r="1.5" />
          <circle cx="5" cy="19" r="1.5" />
          <circle cx="12" cy="19" r="1.5" />
          <circle cx="19" cy="19" r="1.5" />
        </svg>
      </summary>
      <section class="menu" aria-label="Applications">
        <strong>Applications</strong>
        <div class="grid">
          @for (app of apps; track app.name) {
            <a
              [href]="app.url"
              target="_blank"
              rel="noopener noreferrer"
              [attr.aria-current]="app.current ? 'page' : null"
            >
              <span class="icon" [style.--app-color]="app.color">{{ app.initial }}</span>
              <span>{{ app.name }}</span>
              @if (app.current) {
                <span class="current" aria-label="Current application">✓</span>
              }
            </a>
          }
        </div>
      </section>
    </details>
  `,
  styles: `
    :host { display: block; }
    .app-switcher { position: relative; }
    summary {
      display: grid; width: 36px; height: 36px; place-items: center;
      border: 1px solid var(--border); border-radius: 9px;
      background: var(--surface); color: var(--text-muted); cursor: pointer; list-style: none;
    }
    summary::-webkit-details-marker { display: none; }
    summary:hover, details[open] summary { border-color: var(--accent); background: var(--accent-soft); color: var(--accent-text); }
    summary:focus-visible { outline: 3px solid color-mix(in srgb, var(--focus-color) 35%, transparent); outline-offset: 2px; }
    svg { width: 18px; height: 18px; fill: currentColor; }
    .menu {
      position: absolute; top: calc(100% + 10px); right: 0; z-index: 50; width: 300px;
      max-width: calc(100vw - 24px); padding: 14px; border: 1px solid var(--border);
      border-radius: 14px; background: var(--surface); color: var(--text-strong);
      box-shadow: var(--surface-shadow), 0 12px 30px rgb(15 23 42 / 12%);
    }
    .menu > strong { display: block; margin: 0 0 10px; font-size: 13px; }
    .grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 7px; }
    a {
      position: relative; min-height: 92px; display: grid; place-items: center; align-content: center;
      gap: 7px; border: 1px solid transparent; border-radius: 10px; color: var(--text);
      font-size: 12px; font-weight: 650; text-decoration: none;
    }
    a:hover, a:focus-visible { border-color: var(--border); background: var(--surface-muted); color: var(--accent-text); outline: none; }
    .icon {
      display: grid; width: 44px; height: 44px; place-items: center; border-radius: 13px;
      background: color-mix(in srgb, var(--app-color) 15%, var(--surface)); color: var(--app-color);
      font-size: 17px; font-weight: 800;
    }
    .current { position: absolute; top: 7px; right: 8px; color: var(--accent-text); font-size: 11px; }
  `,
})
export class LicenseApplicationSwitcherComponent {
  private readonly http = inject(HttpClient);
  private config: AppConfig = {};

  constructor() {
    this.http.get<AppConfig>('/api/v1/public/app-config').pipe(catchError(() => of(null))).subscribe(config => {
      if (config) this.config = config;
    });
  }

  get apps() {
    return [
      { name: 'ERP', initial: 'E', color: '#287a60', current: false, url: this.url('mainAppUrl', 'http://localhost:14200') },
      { name: 'License', initial: 'L', color: '#6f54bd', current: true, url: this.url('licenseAppUrl', 'http://localhost:14210') },
      { name: 'POS', initial: 'P', color: '#c17a32', current: false, url: this.url('posAppUrl', 'http://localhost:14300') },
      { name: 'Storefront', initial: 'S', color: '#2e77a8', current: false, url: this.url('commerceAppUrl', 'http://localhost:14301') },
    ];
  }

  private url(key: keyof AppConfig, fallback: string): string {
    try {
      const url = new URL(this.config[key] || fallback);
      return url.protocol === 'http:' || url.protocol === 'https:' ? url.origin : fallback;
    } catch {
      return fallback;
    }
  }
}
