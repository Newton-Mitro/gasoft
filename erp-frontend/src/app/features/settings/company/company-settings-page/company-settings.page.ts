import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectorRef, Component, OnDestroy, OnInit, inject } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AuthService } from '../../../../core/auth.service';
import { errorMessage } from '../../../../shared/utils/page-utils';
import { Choice, Field } from '../../../../shared/models/shared.models';
import { RecordFormComponent } from '../../../../shared/components/record-form/record-form.component';
import { OptionDataService } from '../../../../shared/data/option-data.service';
import { Company, CreateCompanyPayload, UpdateCompanyPayload } from '../company.model';
import { CompanyService } from '../company.service';
import { AuthenticatedImageComponent } from '../../../../shared/components/authenticated-image/authenticated-image.component';
import { NotificationService } from '../../../../shared/services/notification.service';
import { FieldValidationDirective } from '../../../../shared/directives/field-validation.directive';
import { TenantLicenseService, TenantLicenseSummary } from '../../license/tenant-license.service';
import { TenantLicenseUsageComponent } from '../../license/tenant-license-usage.component';

@Component({
  selector: 'app-company-settings-page',
  imports: [RouterLink, RecordFormComponent, AuthenticatedImageComponent, FieldValidationDirective, TenantLicenseUsageComponent],
  templateUrl: './company-settings.page.html',
  styleUrls: ['../../../../shared/styles/feature-page.css', './company-settings.page.css'],
})
export class CompanySettingsPageComponent implements OnInit, OnDestroy {
  readonly notifications = inject(NotificationService);
  readonly pageKey = 'companies';
  readonly title = 'Company settings';
  readonly description = 'Manage your company identity, contact details, tax information, and functional currency.';
  readonly fields: Field[] = [
    { key: 'legalName', label: 'Legal name', required: true },
    { key: 'functionalCurrencyCode', label: 'Functional currency', type: 'select', required: true, optionSource: 'currencies' },
    { key: 'phone', label: 'Phone', type: 'tel' },
    { key: 'email', label: 'Contact email', type: 'email' },
    { key: 'website', label: 'Website', type: 'url' },
    { key: 'address', label: 'Street address' },
    { key: 'cityRegion', label: 'City and region/state' },
    { key: 'postalCode', label: 'Postal/ZIP code' },
    { key: 'country', label: 'Country' },
    { key: 'taxId', label: 'Tax/VAT registration number' },
  ];
  readonly createFields: Field[] = [
    { key: 'code', label: 'Company code', required: true },
    { key: 'legalName', label: 'Legal name', required: true },
    { key: 'functionalCurrencyCode', label: 'Functional currency', type: 'select', required: true, optionSource: 'currencies' },
    { key: 'phone', label: 'Phone', type: 'tel' },
    { key: 'email', label: 'Contact email', type: 'email' },
    { key: 'website', label: 'Website', type: 'url' },
    { key: 'address', label: 'Street address' },
    { key: 'cityRegion', label: 'City and region/state' },
    { key: 'postalCode', label: 'Postal/ZIP code' },
    { key: 'country', label: 'Country' },
    { key: 'taxId', label: 'Tax/VAT registration number' },
  ];
  company: Company | null = null;
  licenseSummary: TenantLicenseSummary | null = null;
  form: Record<string, unknown> = {};
  options: Record<string, Choice[]> = {};
  editing = false;
  creating = false;
  loading = false;
  saving = false;
  exporting = false;
  deleting = false;
  logoUploading = false;
  logoError = '';
  logoPreview: string | null = null;
  selectedLogo: File | null = null;
  private logoObjectUrl: string | null = null;
  error = '';
  private routeSubscription?: Subscription;

  constructor(
    private readonly route: ActivatedRoute,
    private readonly router: Router,
    private readonly auth: AuthService,
    private readonly companies: CompanyService,
    private readonly optionData: OptionDataService,
    private readonly licenses: TenantLicenseService,
    private readonly changeDetector: ChangeDetectorRef,
  ) {}

  ngOnInit(): void {
    this.routeSubscription = this.route.data.subscribe(data => {
      this.editing = data['view'] === 'edit';
      this.creating = data['view'] === 'create';
      this.error = '';
      this.form = {};
      this.licenseSummary = null;
      if (!this.editing) this.loadLicenseSummary();
      if (!this.creating) this.loadCompany();
      if (this.editing || this.creating) this.loadCurrencies();
    });
  }

  ngOnDestroy(): void {
    this.routeSubscription?.unsubscribe();
    this.revokeLogoPreview();
  }

  get displayLogoUrl(): string | null {
    return this.logoPreview ?? this.auth.companyLogoUrl() ?? this.company?.logoUrl ?? null;
  }

  get companyInitial(): string {
    const legalName = String(this.form['legalName'] ?? '').trim();
    return legalName ? legalName.charAt(0).toUpperCase() : 'C';
  }

  get canDeleteCompany(): boolean {
    return this.auth.role() === 'Owner';
  }

  get companyLimitReached(): boolean {
    return this.licenseSummary?.companyLimit !== null &&
      this.licenseSummary?.companyLimit !== undefined &&
      this.licenseSummary.companyUsage >= this.licenseSummary.companyLimit;
  }

  onLogoSelected(event: Event): void {
    this.logoError = '';
    const input = event.currentTarget as HTMLInputElement;
    const file = input.files?.[0] ?? null;
    if (!file) return;
    if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || file.size > 5 * 1024 * 1024) {
      this.logoError = 'Choose a JPEG, PNG, or WebP image no larger than 5 MB.';
      input.value = '';
      return;
    }

    input.value = '';
    this.revokeLogoPreview();
    this.selectedLogo = file;
    this.logoObjectUrl = URL.createObjectURL(file);
    this.logoPreview = this.logoObjectUrl;
  }

  uploadLogo(): void {
    const companyId = this.auth.companyId();
    if (!companyId || !this.selectedLogo) return;
    this.logoUploading = true;
    this.logoError = '';
    this.companies.uploadLogo(companyId, this.selectedLogo).subscribe({
      next: company => {
        this.company = company;
        this.auth.updateCompanyLogoUrl(company.logoUrl);
        this.selectedLogo = null;
        this.logoUploading = false;
        this.revokeLogoPreview();
        this.notifications.success('Company logo updated.');
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.logoError = '';
        this.notifications.error(errorMessage(error, 'Could not upload the company logo.'));
        this.logoUploading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  setFormValue(key: string, value: unknown): void {
    this.form[key] = value;
  }

  submit(): void {
    const companyId = this.auth.companyId();
    const legalName = String(this.form['legalName'] ?? '').trim();
    const functionalCurrencyCode = String(this.form['functionalCurrencyCode'] ?? '').trim().toUpperCase();
    if (!companyId || !legalName || legalName.length > 250 ||
      !/^[A-Z]{3}$/.test(functionalCurrencyCode)) {
      this.error = 'Enter a legal name and choose a supported functional currency.';
      return;
    }

    const payload: UpdateCompanyPayload = {
      legalName,
      functionalCurrencyCode,
      phone: String(this.form['phone'] ?? '').trim(),
      email: String(this.form['email'] ?? '').trim(),
      website: String(this.form['website'] ?? '').trim(),
      address: String(this.form['address'] ?? '').trim(),
      cityRegion: String(this.form['cityRegion'] ?? '').trim(),
      postalCode: String(this.form['postalCode'] ?? '').trim(),
      country: String(this.form['country'] ?? '').trim(),
      taxId: String(this.form['taxId'] ?? '').trim(),
    };
    this.saving = true;
    this.error = '';
    this.companies.update(companyId, payload).subscribe({
      next: company => {
        this.company = company;
        this.form = this.toForm(company);
        this.saving = false;
        this.notifications.success('Company settings updated successfully.');
        void this.router.navigateByUrl('/settings/company');
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not save company settings.'));
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  submitCreate(): void {
    const code = String(this.form['code'] ?? '').trim().toUpperCase();
    const legalName = String(this.form['legalName'] ?? '').trim();
    const functionalCurrencyCode = String(this.form['functionalCurrencyCode'] ?? '').trim().toUpperCase();
    if (!/^[A-Z0-9][A-Z0-9_-]{1,29}$/.test(code) ||
      !legalName || legalName.length > 250 ||
      !this.options['currencies']?.some(currency => currency.value === functionalCurrencyCode)) {
      this.error = 'Enter a valid company code and legal name, then choose a supported currency.';
      return;
    }

    const payload: CreateCompanyPayload = {
      code,
      legalName,
      functionalCurrencyCode,
      phone: String(this.form['phone'] ?? '').trim(),
      email: String(this.form['email'] ?? '').trim(),
      website: String(this.form['website'] ?? '').trim(),
      address: String(this.form['address'] ?? '').trim(),
      cityRegion: String(this.form['cityRegion'] ?? '').trim(),
      postalCode: String(this.form['postalCode'] ?? '').trim(),
      country: String(this.form['country'] ?? '').trim(),
      taxId: String(this.form['taxId'] ?? '').trim(),
    };
    this.saving = true;
    this.error = '';
    this.companies.create(payload).subscribe({
      next: company => {
        this.auth.updateCompanyId(company.id);
        if (this.selectedLogo) {
          this.logoUploading = true;
          const selectedLogo = this.selectedLogo;
          this.companies.uploadLogo(company.id, selectedLogo).subscribe({
            next: async uploadedCompany => {
              this.logoUploading = false;
              this.selectedLogo = null;
              this.auth.updateCompanyLogoUrl(uploadedCompany.logoUrl);
              this.revokeLogoPreview();
              await this.finishCreate(company);
            },
            error: async error => {
              this.logoUploading = false;
              this.notifications.error(errorMessage(error, 'The company was created, but its logo could not be uploaded.'));
              await this.finishCreate(company);
            },
          });
          return;
        }
        void this.finishCreate(company);
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not create the company.'));
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private async finishCreate(company: Company): Promise<void> {
    this.saving = false;
    await this.notifications.successDialog(`${company.legalName} was created successfully.`);
    await this.router.navigateByUrl('/settings/company');
    window.location.reload();
  }

  async exportData(): Promise<void> {
    const companyId = this.auth.companyId();
    const companyCode = this.company?.code;
    if (!companyId || !companyCode || this.exporting) return;

    const confirmed = await this.notifications.confirm({
      title: 'Download company data?',
      text: 'The ZIP archive contains sensitive company and financial data. Store it securely.',
      confirmButtonText: 'Download data',
      icon: 'warning',
    });
    if (!confirmed) return;

    this.exporting = true;
    this.companies.exportData(companyId).subscribe({
      next: archive => {
        const url = URL.createObjectURL(archive);
        const link = document.createElement('a');
        link.href = url;
        link.download = `company-data-${companyCode}-${new Date().toISOString().slice(0, 10)}.zip`;
        link.click();
        window.setTimeout(() => URL.revokeObjectURL(url), 1000);
        this.exporting = false;
        this.notifications.success('Company data downloaded.');
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.exporting = false;
        this.notifications.error(errorMessage(error, 'Could not download company data.'));
        this.changeDetector.markForCheck();
      },
    });
  }

  async deleteCompany(): Promise<void> {
    const companyId = this.auth.companyId();
    const company = this.company;
    if (!companyId || !company || this.deleting || !this.canDeleteCompany) return;

    const confirmed = await this.notifications.confirm({
      title: 'Permanently delete this company?',
      text: `You are about to delete ${company.legalName} and its company-specific accounting, tax, sales, purchasing, inventory, expense, fixed asset, budget, bank reconciliation, POS records, uploaded receipts, and logo. Shared workspace records and audit history are retained. The final company in a workspace cannot be deleted.`,
      confirmButtonText: 'Continue to delete',
      confirmButtonVariant: 'danger',
      icon: 'warning',
    });
    if (!confirmed) return;

    const companyCode = await this.notifications.prompt({
      title: 'Confirm company deletion',
      text: `Type ${company.code} exactly to permanently delete this company.`,
      placeholder: company.code,
      confirmButtonText: 'Delete permanently',
      requiredMessage: 'Enter the company code to continue.',
    });
    if (companyCode === null) return;
    if (companyCode.trim().toUpperCase() !== company.code) {
      this.notifications.error('The company code did not match. Nothing was deleted.');
      return;
    }

    this.deleting = true;
    this.companies.delete(companyId).subscribe({
      next: () => this.loadCompaniesAfterDelete(),
      error: error => {
        if (error instanceof HttpErrorResponse && error.error?.companyDeleted === true) {
          this.loadCompaniesAfterDelete(errorMessage(
            error,
            'Company deleted, but some associated files could not be removed.',
          ));
          return;
        }

        this.deleting = false;
        this.notifications.error(errorMessage(error, 'Could not delete the company.'));
        this.changeDetector.markForCheck();
      },
    });
  }

  closeForm(): void {
    void this.router.navigateByUrl('/settings/company');
  }

  private loadCompaniesAfterDelete(warning?: string): void {
    this.companies.getAll().subscribe({
      next: companies => {
        this.deleting = false;
        if (companies.length === 0) {
          this.auth.logout();
          this.notifications.error('No companies remain in this workspace. Sign in again to continue.');
          void this.router.navigateByUrl('/login');
          return;
        }

        this.auth.updateCompanyId(companies[0].id);
        if (warning) {
          this.notifications.error(warning);
        } else {
          this.notifications.success('Company and its company-specific data permanently deleted.');
        }
        window.location.reload();
      },
      error: error => {
        this.deleting = false;
        this.auth.logout();
        this.notifications.error(
          errorMessage(error, 'Company deleted, but the workspace could not be reloaded. Sign in again.'),
        );
        void this.router.navigateByUrl('/login');
      },
    });
  }

  private loadCompany(): void {
    const companyId = this.auth.companyId();
    if (!companyId) {
      this.company = null;
      this.loading = false;
      this.error = 'Choose a company before viewing its settings.';
      return;
    }
    this.loading = true;
    this.companies.getById(companyId).subscribe({
      next: company => {
        this.company = company;
        this.form = {
          ...this.toForm(company),
        };
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not load company settings.'));
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadCurrencies(): void {
    this.optionData.getOptions('currencies').subscribe({
      next: currencies => {
        this.options['currencies'] = currencies;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not load currency options.'));
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadLicenseSummary(): void {
    this.licenses.getSummary().subscribe({
      next: summary => {
        this.licenseSummary = summary;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.notifications.error(errorMessage(error, 'Could not load workspace license usage.'));
      },
    });
  }

  private toForm(company: Company): Record<string, unknown> {
    return {
      legalName: company.legalName,
      functionalCurrencyCode: company.functionalCurrencyCode,
      phone: company.phone ?? '',
      email: company.email ?? '',
      website: company.website ?? '',
      address: company.address ?? '',
      cityRegion: company.cityRegion ?? '',
      postalCode: company.postalCode ?? '',
      country: company.country ?? '',
      taxId: company.taxId ?? '',
    };
  }

  private revokeLogoPreview(): void {
    if (this.logoObjectUrl) URL.revokeObjectURL(this.logoObjectUrl);
    this.logoObjectUrl = null;
    this.logoPreview = null;
  }
}
