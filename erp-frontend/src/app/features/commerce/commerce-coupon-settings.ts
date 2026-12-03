import { CommonModule } from '@angular/common';
import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { InputComponent } from '../../shared/components/input/input.component';
import { CommerceSettingsNav } from './commerce-settings-nav';
import { CommerceStoreSettingsBase } from './commerce-store-settings-base';

@Component({
  selector: 'commerce-coupon-settings',
  imports: [CommonModule, FormsModule, InputComponent, CommerceSettingsNav],
  host: { class: 'commerce-scope commerce-dashboard-scope' },
  styleUrls: ['../../shared/styles/feature-page.css', './commerce-dashboard.css'],
  templateUrl: './commerce-coupon-settings.html',
})
export class CommerceCouponSettings extends CommerceStoreSettingsBase implements OnInit {
  couponDraft = this.defaultCoupon;

  ngOnInit(): void {
    this.loadSettings();
  }

  addCoupon(): void {
    const coupon = {
      ...this.couponDraft,
      code: this.couponDraft.code.trim().toUpperCase(),
      expiresOn: this.couponDraft.expiresOn || null,
      usageLimit: this.couponDraft.usageLimit || null,
    };
    if (!coupon.code || this.storeSettingsForm.coupons.some(item => item.code === coupon.code)) return;
    this.storeSettingsForm.coupons = [...this.storeSettingsForm.coupons, coupon];
    this.couponDraft = this.defaultCoupon;
  }

  removeCoupon(index: number): void {
    this.storeSettingsForm.coupons = this.storeSettingsForm.coupons
      .filter((_, itemIndex) => itemIndex !== index);
  }
}
