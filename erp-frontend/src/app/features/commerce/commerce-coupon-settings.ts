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
  couponError = '';

  ngOnInit(): void {
    this.loadSettings();
  }

  addCoupon(): void {
    this.couponError = '';
    const code = this.couponDraft.code.trim().toUpperCase();
    if (!code) {
      this.couponError = 'Enter a coupon code before adding it.';
      return;
    }
    if (code.length < 2 || code.length > 40 || !/^[A-Z0-9][A-Z0-9_-]*$/.test(code)) {
      this.couponError = 'Use 2–40 letters, numbers, hyphens, or underscores; start with a letter or number.';
      return;
    }
    if (this.storeSettingsForm.coupons.some(item => item.code.trim().toUpperCase() === code)) {
      this.couponError = 'A coupon with this code already exists.';
      return;
    }
    if (this.storeSettingsForm.coupons.length >= 100) {
      this.couponError = 'You can add up to 100 coupons.';
      return;
    }

    const discountValue = Number(this.couponDraft.discountValue);
    if (!Number.isFinite(discountValue) || discountValue <= 0) {
      this.couponError = 'Enter a discount greater than zero.';
      return;
    }
    if (this.couponDraft.discountType === 'percentage' && discountValue >= 100) {
      this.couponError = 'Percentage discounts must be less than 100%.';
      return;
    }

    const minimumSubtotal = Number(this.couponDraft.minimumSubtotal ?? 0);
    if (!Number.isFinite(minimumSubtotal) || minimumSubtotal < 0) {
      this.couponError = 'Enter a valid minimum subtotal of zero or more.';
      return;
    }

    const usageLimit = this.couponDraft.usageLimit === null
      ? null
      : Number(this.couponDraft.usageLimit);
    if (usageLimit !== null && (!Number.isInteger(usageLimit) || usageLimit <= 0)) {
      this.couponError = 'Usage limit must be a positive whole number.';
      return;
    }

    const coupon = {
      ...this.couponDraft,
      code,
      discountValue,
      minimumSubtotal,
      expiresOn: this.couponDraft.expiresOn || null,
      usageLimit,
    };
    this.storeSettingsForm.coupons = [...this.storeSettingsForm.coupons, coupon];
    this.couponDraft = this.defaultCoupon;
  }

  removeCoupon(index: number): void {
    this.storeSettingsForm.coupons = this.storeSettingsForm.coupons
      .filter((_, itemIndex) => itemIndex !== index);
  }
}
