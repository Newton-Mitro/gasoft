import { CommonModule } from '@angular/common';
import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { InputComponent } from '../../shared/components/input/input.component';
import { CommerceStoreSettingsBase } from './commerce-store-settings-base';
import { CommerceSettingsNav } from './commerce-settings-nav';

@Component({
  selector: 'commerce-store-profile',
  imports: [CommonModule, FormsModule, InputComponent, CommerceSettingsNav],
  host: { class: 'commerce-scope commerce-dashboard-scope' },
  styleUrls: ['../../shared/styles/feature-page.css', './commerce-dashboard.css'],
  templateUrl: './commerce-store-profile.html',
})
export class CommerceStoreProfile extends CommerceStoreSettingsBase implements OnInit {
  products: { id: number }[] = [];

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loadPageData(
      company => forkJoin({
        settings: this.api.getCommerceStoreSettings(company.id),
        products: this.api.getProducts(company.id),
      }),
      result => {
        this.applyStoreSettings(result.settings);
        this.products = result.products;
      },
      'Could not load store profile.',
    );
  }
}
