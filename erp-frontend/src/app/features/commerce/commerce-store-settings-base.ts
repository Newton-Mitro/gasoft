import { appBrandingConfig } from '../../app-branding.config';
import { CommerceCoupon, CommerceStoreSettings } from './commerce-api.service';
import { CommercePageBase } from './commerce-page-base';
import { apiErrorMessage } from './api-error';

export type CommerceStoreSettingsUpdate = Pick<
  CommerceStoreSettings,
  'storeSlug' | 'isEnabled' | 'cashOnDeliveryEnabled' | 'sslCommerzEnabled' | 'stripeEnabled' |
  'deliveryMethods' | 'coupons' | 'taxCalculationEnabled' | 'couponsEnabled' | 'loyaltyEnabled' |
  'customerAccountsEnabled' | 'deliveryMethodsEnabled'
>;

export abstract class CommerceStoreSettingsBase extends CommercePageBase {
  storeSettings: CommerceStoreSettings | null = null;
  storeSettingsForm: CommerceStoreSettingsUpdate = {
    storeSlug: '',
    isEnabled: false,
    cashOnDeliveryEnabled: true,
    sslCommerzEnabled: false,
    stripeEnabled: false,
    deliveryMethods: [{ name: 'Standard delivery', charge: 0 }],
    coupons: [],
    taxCalculationEnabled: true,
    couponsEnabled: true,
    loyaltyEnabled: true,
    customerAccountsEnabled: true,
    deliveryMethodsEnabled: true,
  };
  saving = false;

  protected applyStoreSettings(settings: CommerceStoreSettings): void {
    this.storeSettings = settings;
    this.storeSettingsForm = {
      storeSlug: settings.storeSlug,
      isEnabled: settings.isEnabled,
      cashOnDeliveryEnabled: settings.cashOnDeliveryEnabled,
      sslCommerzEnabled: settings.sslCommerzEnabled,
      stripeEnabled: settings.stripeEnabled,
      deliveryMethods: settings.deliveryMethods,
      coupons: settings.coupons,
      taxCalculationEnabled: settings.taxCalculationEnabled,
      couponsEnabled: settings.couponsEnabled,
      loyaltyEnabled: settings.loyaltyEnabled,
      customerAccountsEnabled: settings.customerAccountsEnabled,
      deliveryMethodsEnabled: settings.deliveryMethodsEnabled,
    };
  }

  saveStoreSettings(successMessage = 'Store settings saved.'): void {
    const companyId = this.company?.id;
    if (!companyId) return;
    this.saving = true;
    this.api.saveCommerceStoreSettings(companyId, this.storeSettingsForm).subscribe({
      next: settings => {
        this.applyStoreSettings(settings);
        this.saving = false;
        this.toast.success(successMessage, { className: 'app-toast app-toast-success' });
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        this.toast.error(apiErrorMessage(error, 'Could not save your store settings.'), {
          className: 'app-toast app-toast-error',
        });
        this.changeDetector.markForCheck();
      },
    });
  }

  get storefrontUrl(): string {
    const slug = this.storeSettings?.storeSlug ?? this.storeSettingsForm.storeSlug;
    return slug
      ? `${appBrandingConfig.commerceAppUrl.replace(/\/+$/, '')}/shop/${encodeURIComponent(slug)}`
      : '';
  }

  protected loadSettings(): void {
    this.loadPageData(
      company => this.api.getCommerceStoreSettings(company.id),
      settings => this.applyStoreSettings(settings),
      'Could not load store settings.',
    );
  }

  protected get defaultCoupon(): CommerceCoupon {
    return {
      code: '',
      discountType: 'percentage',
      discountValue: 10,
      expiresOn: null,
      minimumSubtotal: 0,
      usageLimit: null,
    };
  }
}
