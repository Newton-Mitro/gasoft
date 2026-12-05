import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';

@Component({
  selector: 'commerce-settings-nav',
  imports: [RouterLink, RouterLinkActive],
  styleUrl: './commerce-settings-nav.css',
  template: `
    <nav class="commerce-settings-nav" aria-label="Store settings pages">
      <a routerLink="/commerce/store-settings/profile" routerLinkActive="active"><i class="fa-solid fa-store" aria-hidden="true"></i><span>Store profile</span></a>
      <a routerLink="/commerce/store-settings/features" routerLinkActive="active"><i class="fa-solid fa-sliders" aria-hidden="true"></i><span>Features</span></a>
      <a routerLink="/commerce/store-settings/payments" routerLinkActive="active"><i class="fa-solid fa-credit-card" aria-hidden="true"></i><span>Payment methods</span></a>
      <a routerLink="/commerce/store-settings/delivery" routerLinkActive="active"><i class="fa-solid fa-truck-fast" aria-hidden="true"></i><span>Delivery methods</span></a>
      <a routerLink="/commerce/store-settings/coupons" routerLinkActive="active"><i class="fa-solid fa-ticket" aria-hidden="true"></i><span>Coupons</span></a>
    </nav>
  `,
})
export class CommerceSettingsNav {}
