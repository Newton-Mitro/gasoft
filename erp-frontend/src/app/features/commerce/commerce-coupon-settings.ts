import { CommonModule } from '@angular/common';
import { Component, ElementRef, inject, OnInit, ViewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { InputComponent } from '../../shared/components/input/input.component';
import { PageChange, PaginationComponent } from '../../shared/components/pagination/pagination.component';
import { NotificationService } from '../../shared/services/notification.service';
import { CommerceCoupon } from './commerce-api.service';
import { CommerceStoreSettingsBase } from './commerce-store-settings-base';
import { apiErrorMessage } from './api-error';

interface CouponEntry {
  originalCode: string;
  coupon: CommerceCoupon;
}

@Component({
  selector: 'commerce-coupon-settings',
  imports: [CommonModule, FormsModule, InputComponent, PaginationComponent],
  host: { class: 'commerce-scope commerce-dashboard-scope' },
  styleUrls: ['../../shared/styles/feature-page.css', './commerce-dashboard.css', './commerce-coupon-settings.css'],
  templateUrl: './commerce-coupon-settings.html',
})
export class CommerceCouponSettings extends CommerceStoreSettingsBase implements OnInit {
  @ViewChild('couponDialog') private couponDialog?: ElementRef<HTMLDialogElement>;

  private readonly notifications = inject(NotificationService);

  couponDraft = this.defaultCoupon;
  couponError = '';
  editingOriginalCode: string | null = null;
  coupons: CouponEntry[] = [];
  totalCouponCount = 0;
  couponPage = 1;
  couponPageSize = 25;
  couponTotalPages = 0;
  couponLoading = false;

  ngOnInit(): void {
    this.loadCoupons();
  }

  get couponPreviewCode(): string {
    return this.couponDraft.code.trim().toUpperCase() || 'YOUR CODE';
  }

  get couponPreviewDiscount(): string {
    const discount = Number(this.couponDraft.discountValue);
    const value = Number.isFinite(discount) ? discount : 0;
    if (this.couponDraft.discountType === 'percentage') return `${value}% off`;
    return `${this.company?.functionalCurrencyCode ?? ''} ${value.toFixed(2)} off`.trim();
  }

  loadCoupons(): void {
    this.couponPage = 1;
    this.loadPageData(
      company => this.api.getCommerceCouponsPage(company.id, this.couponPage, this.couponPageSize),
      result => this.applyCouponPage(result),
      'Could not load coupons.',
    );
  }

  openCreateCouponDialog(): void {
    this.editingOriginalCode = null;
    this.couponDraft = this.defaultCoupon;
    this.couponError = '';
    this.couponDialog?.nativeElement.showModal();
  }

  openEditCouponDialog(entry: CouponEntry): void {
    this.editingOriginalCode = entry.originalCode;
    this.couponDraft = { ...entry.coupon };
    this.couponError = '';
    this.couponDialog?.nativeElement.showModal();
  }

  closeCouponDialog(): void {
    if (this.couponDialog?.nativeElement.open) this.couponDialog.nativeElement.close();
  }

  cancelCouponDialog(event: Event): void {
    event.preventDefault();
    if (!this.saving) this.closeCouponDialog();
  }

  onCouponDialogClosed(): void {
    this.editingOriginalCode = null;
    this.couponDraft = this.defaultCoupon;
    this.couponError = '';
    this.changeDetector.markForCheck();
  }

  saveCoupon(): void {
    this.couponError = '';
    const coupon = this.normalizeCoupon(this.couponDraft);
    if (!coupon) return;
    if (this.editingOriginalCode === null && this.totalCouponCount >= 100) {
      this.couponError = 'You can add up to 100 coupons.';
      return;
    }

    const companyId = this.company?.id;
    if (!companyId) return;
    this.saving = true;
    const editingCode = this.editingOriginalCode;
    const request = editingCode === null
      ? this.api.createCommerceCoupon(companyId, coupon)
      : this.api.updateCommerceCoupon(companyId, editingCode, coupon);
    request.subscribe({
      next: savedCoupon => {
        this.saving = false;
        if (editingCode === null) {
          this.totalCouponCount += 1;
          this.couponPage = Math.max(1, Math.ceil(this.totalCouponCount / this.couponPageSize));
          if (this.couponPage === 1) {
            this.coupons = [
              ...this.coupons,
              { originalCode: savedCoupon.code, coupon: { ...savedCoupon } },
            ];
            this.couponTotalPages = 1;
            this.couponLoading = false;
          } else {
            this.loadCouponPage(companyId);
          }
        } else {
          this.loadCouponPage(companyId);
        }
        this.closeCouponDialog();
        this.toast.success(editingCode === null ? 'Coupon added.' : 'Coupon saved.', {
          className: 'app-toast app-toast-success',
        });
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        this.toast.error(apiErrorMessage(
          error,
          editingCode === null ? 'Could not add this coupon.' : 'Could not save this coupon.',
        ), {
          className: 'app-toast app-toast-error',
        });
        this.changeDetector.markForCheck();
      },
    });
  }

  async removeCoupon(code: string): Promise<void> {
    const companyId = this.company?.id;
    if (!companyId) return;
    const confirmed = await this.notifications.confirm({
      title: 'Remove this coupon?',
      text: `The coupon ${code} will no longer be available at checkout.`,
      confirmButtonText: 'Remove coupon',
      confirmButtonVariant: 'danger',
      icon: 'warning',
    });
    if (!confirmed) return;

    this.saving = true;
    this.api.deleteCommerceCoupon(companyId, code).subscribe({
      next: () => {
        this.saving = false;
        this.toast.success('Coupon removed.', { className: 'app-toast app-toast-success' });
        this.loadCouponPage(companyId);
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        this.toast.error(apiErrorMessage(error, 'Could not remove this coupon.'), {
          className: 'app-toast app-toast-error',
        });
        this.changeDetector.markForCheck();
      },
    });
  }

  onCouponPageChange(change: PageChange): void {
    if (!this.company) return;
    this.couponPage = change.page;
    this.couponPageSize = change.pageSize;
    this.loadCouponPage(this.company.id);
  }

  private loadCouponPage(companyId: number): void {
    this.couponLoading = true;
    this.api.getCommerceCouponsPage(companyId, this.couponPage, this.couponPageSize).subscribe({
      next: result => {
        this.applyCouponPage(result);
        this.couponLoading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.couponLoading = false;
        this.toast.error(apiErrorMessage(error, 'Could not load coupons.'), {
          className: 'app-toast app-toast-error',
        });
        this.changeDetector.markForCheck();
      },
    });
  }

  private applyCouponPage(result: {
    items: CommerceCoupon[];
    page: number;
    pageSize: number;
    totalCount: number;
    totalPages: number;
  }): void {
    this.coupons = result.items.map(coupon => ({ originalCode: coupon.code, coupon: { ...coupon } }));
    this.couponPage = result.page;
    this.couponPageSize = result.pageSize;
    this.totalCouponCount = result.totalCount;
    this.couponTotalPages = result.totalPages;
  }

  private normalizeCoupon(input: CommerceCoupon): CommerceCoupon | null {
    const code = input.code.trim().toUpperCase();
    if (!code) {
      this.couponError = this.editingOriginalCode === null
        ? 'Enter a coupon code before adding it.'
        : 'Enter a coupon code before saving it.';
      return null;
    }
    if (code.length < 2 || code.length > 40 || !/^[A-Z0-9][A-Z0-9_-]*$/.test(code)) {
      this.couponError = 'Use 2–40 letters, numbers, hyphens, or underscores; start with a letter or number.';
      return null;
    }

    const discountValue = Number(input.discountValue);
    if (!Number.isFinite(discountValue) || discountValue <= 0) {
      this.couponError = 'Enter a discount greater than zero.';
      return null;
    }
    if (input.discountType === 'percentage' && discountValue >= 100) {
      this.couponError = 'Percentage discounts must be less than 100%.';
      return null;
    }

    const minimumSubtotal = Number(input.minimumSubtotal ?? 0);
    if (!Number.isFinite(minimumSubtotal) || minimumSubtotal < 0) {
      this.couponError = 'Enter a valid minimum subtotal of zero or more.';
      return null;
    }

    const usageLimit = input.usageLimit === null ? null : Number(input.usageLimit);
    if (usageLimit !== null && (!Number.isInteger(usageLimit) || usageLimit <= 0)) {
      this.couponError = 'Usage limit must be a positive whole number.';
      return null;
    }

    return {
      ...input,
      code,
      discountValue,
      minimumSubtotal,
      expiresOn: input.expiresOn || null,
      usageLimit,
    };
  }
}
