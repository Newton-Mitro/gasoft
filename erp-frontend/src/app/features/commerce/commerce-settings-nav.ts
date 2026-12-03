import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';

@Component({
  selector: 'commerce-settings-nav',
  imports: [RouterLink, RouterLinkActive],
  template: `
    <nav class="commerce-settings-nav" aria-label="Store settings pages">
      <a routerLink="/commerce/store-settings/profile" routerLinkActive="active">Store profile</a>
      <a routerLink="/commerce/store-settings/payments" routerLinkActive="active">Payment methods</a>
      <a routerLink="/commerce/store-settings/delivery" routerLinkActive="active">Delivery methods</a>
      <a routerLink="/commerce/store-settings/coupons" routerLinkActive="active">Coupons</a>
    </nav>
  `,
})
export class CommerceSettingsNav {}
