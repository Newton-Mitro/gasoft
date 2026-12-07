import { Component } from '@angular/core';
import { posBranding } from '../core/pos-branding';

@Component({
  selector: 'pos-app-switcher',
  standalone: true,
  template: `
    <details class="app-switcher">
      <summary aria-label="Switch application" title="Switch application">
        <svg viewBox="0 0 24 24" aria-hidden="true">
          <circle cx="5" cy="5" r="1.5" /><circle cx="12" cy="5" r="1.5" /><circle cx="19" cy="5" r="1.5" />
          <circle cx="5" cy="12" r="1.5" /><circle cx="12" cy="12" r="1.5" /><circle cx="19" cy="12" r="1.5" />
          <circle cx="5" cy="19" r="1.5" /><circle cx="12" cy="19" r="1.5" /><circle cx="19" cy="19" r="1.5" />
        </svg>
      </summary>
      <section class="menu" aria-label="Applications">
        <strong>Applications</strong>
        <div class="grid">
          @for (app of apps; track app.name) {
            <a [href]="app.url" target="_blank" rel="noopener noreferrer" [attr.aria-current]="app.current ? 'page' : null">
              <span class="icon" [style.--app-color]="app.color">{{ app.initial }}</span>
              <span>{{ app.name }}</span>
              @if (app.current) { <span class="current" aria-label="Current application">✓</span> }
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
      display: grid; width: 34px; height: 34px; place-items: center; padding: 0;
      border: 1px solid var(--line); border-radius: 9px; background: var(--paper);
      color: var(--muted); cursor: pointer; list-style: none;
    }
    summary::-webkit-details-marker { display: none; }
    summary:hover, details[open] summary { border-color: var(--accent); background: var(--accent-soft); color: var(--accent-text); }
    summary:focus-visible { outline: 3px solid color-mix(in srgb, var(--focus-color) 35%, transparent); }
    svg { width: 18px; height: 18px; fill: currentColor; }
    .menu {
      position: absolute; top: calc(100% + 10px); right: 0; z-index: 50; width: 300px;
      max-width: calc(100vw - 24px); padding: 14px; border: 1px solid var(--line);
      border-radius: 14px; background: var(--paper); color: var(--ink-strong); box-shadow: var(--shadow);
    }
    .menu > strong { display: block; margin: 0 0 10px; font-size: 13px; }
    .grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 7px; }
    a {
      position: relative; min-height: 92px; display: grid; place-items: center; align-content: center;
      gap: 7px; border: 1px solid transparent; border-radius: 10px; color: var(--ink);
      font-size: 12px; font-weight: 650; text-decoration: none;
    }
    a:hover, a:focus-visible { border-color: var(--line); background: var(--surface-muted); color: var(--accent-text); outline: none; }
    .icon {
      display: grid; width: 44px; height: 44px; place-items: center; border-radius: 13px;
      background: color-mix(in srgb, var(--app-color) 15%, var(--paper)); color: var(--app-color);
      font-size: 17px; font-weight: 800;
    }
    .current { position: absolute; top: 7px; right: 8px; color: var(--accent-text); font-size: 11px; }
  `,
})
export class PosApplicationSwitcherComponent {
  get apps() {
    return [
      { name: 'ERP', initial: 'E', color: '#287a60', url: posBranding.mainAppUrl, current: false },
      { name: 'License', initial: 'L', color: '#6f54bd', url: posBranding.licenseAppUrl, current: false },
      { name: 'POS', initial: 'P', color: '#c17a32', url: posBranding.posAppUrl, current: true },
      { name: 'Storefront', initial: 'S', color: '#2e77a8', url: posBranding.commerceAppUrl, current: false },
    ];
  }
}
