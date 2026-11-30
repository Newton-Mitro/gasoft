import { Component } from '@angular/core';

@Component({
  selector: 'storefront-home',
  template: `
    <main>
      <span class="brand-mark" aria-hidden="true">f.</span>
      <p class="eyebrow">FINORA STOREFRONT</p>
      <h1>Your next favorite is just a store link away.</h1>
      <p>Open a store link to explore its collection.</p>
    </main>
  `,
  styles: `
    :host {
      display: grid;
      min-height: 100vh;
      place-items: center;
      padding: 24px;
      text-align: center;
    }

    main {
      display: grid;
      justify-items: center;
      max-width: 440px;
      gap: 14px;
    }

    .brand-mark {
      display: grid;
      width: 52px;
      height: 52px;
      place-items: center;
      border-radius: 17px;
      background: var(--accent);
      color: white;
      font: 30px Georgia, serif;
    }

    .eyebrow {
      margin: 10px 0 0;
      color: var(--accent-text);
      font-size: 10px;
      font-weight: 800;
      letter-spacing: 1.8px;
    }

    h1 {
      margin: 0;
      color: var(--text-strong);
      font: 400 clamp(32px, 6vw, 48px) / 1.1 Georgia, serif;
    }

    main > p:last-child {
      margin: 0;
      color: var(--text-muted);
      font-size: 14px;
    }
  `,
})
export class StorefrontHome {}
