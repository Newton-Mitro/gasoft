import { ChangeDetectorRef, Component, OnDestroy, OnInit, inject } from '@angular/core';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { combineLatest, Subscription } from 'rxjs';
import { errorMessage } from '../../../../shared/utils/page-utils';
import { RecordFormComponent } from '../../../../shared/components/record-form/record-form.component';
import { PageChange, PaginationComponent } from '../../../../shared/components/pagination/pagination.component';
import { Choice, Field, RecordFormMode } from '../../../../shared/models/shared.models';
import { OptionDataService } from '../../../../shared/data/option-data.service';
import { Party, PartyPayload } from '../party.model';
import { PartyKind, PartyService } from '../party.service';
import { NotificationService } from '../../../../shared/services/notification.service';

@Component({
  selector: 'app-parties-page',
  imports: [RouterLink, RecordFormComponent, PaginationComponent],
  templateUrl: './parties.page.html',
  styleUrls: ['../../../../shared/styles/feature-page.css', './parties.page.css'],
})
export class PartiesPageComponent implements OnInit, OnDestroy {
  readonly notifications = inject(NotificationService);
  readonly pageKey = 'parties';
  partyKind: PartyKind | null = null;
  get title(): string {
    if (this.partyKind === 'customer') return 'Customers';
    if (this.partyKind === 'supplier') return 'Suppliers';
    return 'Customers & suppliers';
  }
  get description(): string {
    if (this.partyKind === 'customer') return 'Maintain your customer directory. Customer numbers are assigned automatically.';
    if (this.partyKind === 'supplier') return 'Maintain your supplier directory. Supplier numbers are assigned automatically.';
    return 'Maintain your customer and supplier directory. Party numbers are assigned automatically.';
  }
  get singularTitle(): string {
    if (this.partyKind === 'customer') return 'customer';
    if (this.partyKind === 'supplier') return 'supplier';
    return 'customer or supplier';
  }
  readonly fields: Field[] = [
    { key: 'partyNo', label: 'Party number', required: true },
    { key: 'displayName', label: 'Display name', required: true },
    { key: 'isCustomer', label: 'Customer', type: 'checkbox' },
    { key: 'isSupplier', label: 'Supplier', type: 'checkbox' },
    { key: 'email', label: 'Email', type: 'email' },
    { key: 'phone', label: 'Phone' },
    { key: 'defaultCurrencyCode', label: 'Default currency', type: 'select', optionSource: 'currencies' },
  ];
  private readonly createFields = this.fields.filter(field => field.key !== 'partyNo');
  get indexPath(): string {
    if (this.partyKind === 'customer') return '/customers';
    if (this.partyKind === 'supplier') return '/suppliers';
    return '/parties';
  }
  rows: Party[] = [];
  totalCount = 0;
  page = 1;
  pageSize = 25;
  totalPages = 0;
  form: Record<string, unknown> = {};
  options: Record<string, Choice[]> = {};
  loading = false;
  saving = false;
  error = '';
  view: 'index' | 'create' | 'edit' = 'index';
  private routeSubscription?: Subscription;
  private currentRecordId: number | null = null;

  constructor(
    private readonly route: ActivatedRoute,
    private readonly router: Router,
    private readonly parties: PartyService,
    private readonly optionData: OptionDataService,
    private readonly changeDetector: ChangeDetectorRef,
  ) {}

  ngOnInit(): void {
    this.routeSubscription = combineLatest([this.route.data, this.route.paramMap]).subscribe(([data, params]) => {
      const view = data['view'];
      this.partyKind = data['partyType'] === 'customer' || data['partyType'] === 'supplier'
        ? data['partyType']
        : null;
      this.view = view === 'create' || view === 'edit' ? view : 'index';
      this.currentRecordId = toRecordId(params);
      this.error = '';
      if (this.view === 'create') {
        this.form = {
          isCustomer: this.partyKind === 'customer',
          isSupplier: this.partyKind === 'supplier',
        };
        this.loading = false;
        this.loadCurrencyOptions();
      } else if (this.view === 'edit') {
        this.loadCurrencyOptions();
        this.loadRecord();
      } else {
        this.loadRows();
      }
    });
  }

  ngOnDestroy(): void {
    this.routeSubscription?.unsubscribe();
  }

  get formMode(): RecordFormMode {
    return this.view === 'edit' ? 'edit' : 'create';
  }

  get formFields(): Field[] {
    return this.view === 'create' ? this.createFields : this.fields;
  }

  setFormValue(key: string, value: unknown): void {
    this.form[key] = value;
  }

  submit(): void {
    const payload: PartyPayload = {
      partyNo: String(this.form['partyNo'] ?? '').trim(),
      displayName: String(this.form['displayName'] ?? '').trim(),
      isCustomer: Boolean(this.form['isCustomer']),
      isSupplier: Boolean(this.form['isSupplier']),
      email: optionalTrimmedString(this.form['email']),
      phone: optionalTrimmedString(this.form['phone']),
      defaultCurrencyCode: optionalTrimmedString(this.form['defaultCurrencyCode']),
    };
    if (!payload.partyNo || !payload.displayName || (!payload.isCustomer && !payload.isSupplier)) {
      this.error = 'Enter a party number and display name, and choose customer, supplier, or both.';
      return;
    }

    let request;
    if (this.view === 'edit') {
      if (this.currentRecordId === null) {
        this.error = 'A valid party ID is required to update this record.';
        return;
      }
      request = this.parties.update(this.currentRecordId, payload);
    } else {
      request = this.parties.create(payload);
    }

    this.saving = true;
    this.error = '';
    request.subscribe({
      next: () => {
        this.saving = false;
        this.notifications.success(`${this.title} ${this.view === 'edit' ? 'updated' : 'created'} successfully.`);
        void this.router.navigateByUrl(this.indexPath);
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not save this customer or supplier.'));
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  closeForm(): void {
    void this.router.navigateByUrl(this.indexPath);
  }

  onPageChange(change: PageChange): void {
    this.page = change.page;
    this.pageSize = change.pageSize;
    this.loadRows();
  }

  partyInitial(displayName: string): string {
    return displayName.trim().charAt(0).toLocaleUpperCase() || '?';
  }

  partyTypeLabel(party: Party): string {
    if (party.isCustomer && party.isSupplier) return 'Customer & supplier';
    return party.isCustomer ? 'Customer' : 'Supplier';
  }

  partyTypeClass(party: Party): string {
    return party.isCustomer && party.isSupplier
      ? 'party-kind-combined'
      : party.isCustomer
        ? 'party-kind-customer'
        : 'party-kind-supplier';
  }

  loyaltyPointsLabel(value: number): string {
    return value.toLocaleString();
  }

  private loadCurrencyOptions(): void {
    this.optionData.getOptions('currencies').subscribe({
      next: options => {
        this.options = { ...this.options, currencies: options };
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not load currency options.'));
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadRows(): void {
    this.loading = true;
    this.parties.getPage(this.page, this.pageSize, this.partyKind).subscribe({
      next: result => {
        this.rows = result.items;
        this.page = result.page;
        this.pageSize = result.pageSize;
        this.totalCount = result.totalCount;
        this.totalPages = result.totalPages;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, `Could not load ${this.title.toLowerCase()}.`));
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadRecord(): void {
    if (this.currentRecordId === null) {
      this.error = 'A valid party ID is required to edit this record.';
      return;
    }
    this.loading = true;
    this.parties.getById(this.currentRecordId).subscribe({
      next: party => {
        this.form = {
          partyNo: party.partyNo,
          displayName: party.displayName,
          isCustomer: party.isCustomer,
          isSupplier: party.isSupplier,
          email: party.email ?? '',
          phone: party.phone ?? '',
          defaultCurrencyCode: party.defaultCurrencyCode ?? '',
        };
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not load this customer or supplier.'));
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }
}

function optionalTrimmedString(value: unknown): string | null {
  const text = String(value ?? '').trim();
  return text || null;
}

function toRecordId(params: ParamMap): number | null {
  const id = Number(params.get('recordId'));
  return Number.isSafeInteger(id) && id > 0 ? id : null;
}
