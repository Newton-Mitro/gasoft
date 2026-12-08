import { ChangeDetectorRef, Component, OnDestroy, OnInit, inject } from '@angular/core';
import { ApiService } from '../../../../core/api.service';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { combineLatest, Subscription } from 'rxjs';
import { BusinessService } from '../../data-access/business.service';
import { SalesInvoicePostingPayload, TaxAccountMapping } from '../../data-access/business.models';
import { errorMessage } from '../../../../shared/utils/page-utils';
import { DocumentLineForm, Choice, Field, RecordFormMode } from '../../../../shared/models/shared.models';
import { RecordFormComponent } from '../../../../shared/components/record-form/record-form.component';
import { PageChange, PaginationComponent } from '../../../../shared/components/pagination/pagination.component';
import { OptionDataService } from '../../../../shared/data/option-data.service';
import { SalesInvoice, SalesInvoiceLine, SalesInvoicePayload } from '../sales-invoice.model';
import { SalesInvoiceService } from '../sales-invoice.service';
import { NotificationService } from '../../../../shared/services/notification.service';

const DOCUMENT_OPTIONS = ['parties', 'currencies', 'accounts', 'taxCodes'];
const POSTING_OPTIONS = ['journals', 'periods', 'accounts'];

interface CustomerOption {
  id: number;
  partyNo: string;
  displayName: string;
  isCustomer: boolean;
}

@Component({
  selector: 'app-sales-invoices-page',
  imports: [RouterLink, RecordFormComponent, PaginationComponent],
  templateUrl: './sales-invoices.page.html',
  styleUrls: ['../../../../shared/styles/feature-page.css', './sales-invoices.page.css'],
})
export class SalesInvoicesPageComponent implements OnInit, OnDestroy {
  readonly notifications = inject(NotificationService);
  readonly pageKey = 'sales-invoices';
  readonly title = 'Sales invoices';
  readonly description = 'Create customer invoices and track their accounting status.';
  readonly fields: Field[] = [
    { key: 'partyId', label: 'Customer', type: 'select', required: true, optionSource: 'parties' },
    { key: 'invoiceNumber', label: 'Invoice number', required: true },
    { key: 'invoiceDate', label: 'Invoice date', type: 'date', required: true },
    { key: 'dueDate', label: 'Due date', type: 'date', required: true },
    { key: 'currencyCode', label: 'Currency code', type: 'select', required: true, optionSource: 'currencies' },
    { key: 'exchangeRate', label: 'Exchange rate', type: 'number', required: true },
  ];
  readonly indexPath = '/sales-invoices';
  rows: SalesInvoice[] = [];
  totalCount = 0;
  page = 1;
  pageSize = 25;
  totalPages = 0;
  customers: CustomerOption[] = [];
  form: Record<string, unknown> = {};
  options: Record<string, Choice[]> = {};
  documentLines: DocumentLineForm[] = [];
  postingFields: Field[] = [];
  postingTaxCodeIds: number[] = [];
  postingInvoiceId: number | null = null;
  postingLoading = false;
  loading = false;
  saving = false;
  error = '';
  currentInvoice: SalesInvoice | null = null;
  view: 'index' | 'create' | 'edit' | 'show' = 'index';
  private routeSubscription?: Subscription;
  private currentRecordId: number | null = null;

  constructor(
    private readonly route: ActivatedRoute,
    private readonly router: Router,
    private readonly invoices: SalesInvoiceService,
    private readonly api: ApiService,
    private readonly business: BusinessService,
    private readonly optionData: OptionDataService,
    private readonly changeDetector: ChangeDetectorRef,
  ) {}

  ngOnInit(): void {
    this.routeSubscription = combineLatest([this.route.data, this.route.paramMap]).subscribe(([data, params]) => {
      const view = data['view'];
      this.view = view === 'create' || view === 'edit' || view === 'show' ? view : 'index';
      this.currentRecordId = toRecordId(params);
      this.currentInvoice = null;
      this.error = '';
      this.postingInvoiceId = null;
      if (this.view === 'create') {
        this.form = { exchangeRate: 1 };
        this.documentLines = [newDocumentLine()];
        this.loading = false;
        this.loadOptions(DOCUMENT_OPTIONS);
      } else if (this.view === 'edit') {
        this.loadOptions(DOCUMENT_OPTIONS);
        this.loadRecord();
      } else if (this.view === 'show') {
        this.loadOptions(DOCUMENT_OPTIONS);
        this.loadRecord();
      } else {
        this.loadCustomers();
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

  setFormValue(key: string, value: unknown): void {
    this.form[key] = value;
  }

  setDocumentLines(lines: DocumentLineForm[]): void {
    this.documentLines = lines;
  }

  submit(): void {
    const partyId = Number(this.form['partyId']);
    const exchangeRate = Number(this.form['exchangeRate']);
    const invoiceDate = String(this.form['invoiceDate'] ?? '');
    const dueDate = String(this.form['dueDate'] ?? '');
    if (!isDateOnly(invoiceDate) || !isDateOnly(dueDate)) {
      this.error = 'Enter a valid invoice date and due date.';
      return;
    }
    if (dueDate < invoiceDate) {
      this.error = 'Due date must be on or after the invoice date.';
      return;
    }
    if (!isPositiveId(partyId) || !String(this.form['invoiceNumber'] ?? '').trim() ||
      !String(this.form['currencyCode'] ?? '').trim() || !Number.isFinite(exchangeRate) || exchangeRate <= 0 ||
      !this.documentLines.length || this.documentLines.some(line =>
        !isPositiveId(Number(line.accountId)) ||
        !String(line.description ?? '').trim() ||
        !Number.isFinite(Number(line.quantity)) || Number(line.quantity) <= 0 ||
        !Number.isFinite(Number(line.unitPrice)) || Number(line.unitPrice) < 0 ||
        (line.taxCodeId !== null && line.taxCodeId !== undefined && !isPositiveId(Number(line.taxCodeId))) ||
        (line.taxCodeIds?.some(id => !isPositiveId(Number(id))) ?? false))) {
      this.error = 'Complete the invoice details and add valid invoice lines.';
      return;
    }

    const payload: SalesInvoicePayload = {
      partyId,
      invoiceNumber: String(this.form['invoiceNumber']).trim(),
      invoiceDate,
      dueDate,
      currencyCode: String(this.form['currencyCode']),
      exchangeRate,
      lines: this.documentLines.map(line => ({
        accountId: Number(line.accountId),
        taxCodeId: selectedTaxCodeIds(line)[0] ?? null,
        taxCodeIds: selectedTaxCodeIds(line),
        description: line.description.trim(),
        quantity: Number(line.quantity),
        unitPrice: Number(line.unitPrice),
      })),
    };

    let request;
    if (this.view === 'edit') {
      if (this.currentRecordId === null) {
        this.error = 'A valid sales invoice ID is required to update this record.';
        return;
      }
      request = this.invoices.update(this.currentRecordId, payload);
    } else {
      request = this.invoices.create(payload);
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
        this.notifications.error(errorMessage(error, 'Could not save this sales invoice.'));
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  closeForm(): void {
    void this.router.navigateByUrl(this.indexPath);
  }

  optionLabel(source: string, value: string | number | null): string {
    if (value === null) return '—';
    return this.options[source]?.find(option => String(option.value) === String(value))?.label ?? String(value);
  }

  formatNumber(value: number | string, maximumFractionDigits = 2): string {
    const number = Number(value);
    if (!Number.isFinite(number)) return '—';
    return new Intl.NumberFormat(undefined, {
      minimumFractionDigits: 2,
      maximumFractionDigits,
    }).format(number);
  }

  formatLineSubtotal(line: SalesInvoiceLine): string {
    return this.formatNumber(Number(line.quantity) * Number(line.unitPrice));
  }

  getCustomerName(customerId: number): string {
    return this.customers.find(customer => customer.id === customerId)?.displayName ??
      `Customer #${customerId}`;
  }

  getCustomerNumber(customerId: number): string | null {
    return this.customers.find(customer => customer.id === customerId)?.partyNo ?? null;
  }

  taxCodeLabel(line: SalesInvoiceLine): string {
    const components = line.taxComponents?.map(component => component.code);
    if (components?.length) return components.join(' + ');
    return this.optionLabel('taxCodes', line.taxCodeId);
  }

  hasOutstandingBalance(invoice: SalesInvoice | null): boolean {
    return invoice?.status === 'Posted' &&
      Number(invoice.grandTotal) - Number(invoice.allocatedTotal) > 0 &&
      Number(invoice.creditedTotal) === 0 &&
      Number(invoice.refundedTotal) === 0;
  }

  openPostForm(invoice: SalesInvoice): void {
    if (invoice.status !== 'Draft') return;
    this.postingInvoiceId = invoice.id;
    this.postingLoading = true;
    this.error = '';
    this.invoices.getById(invoice.id).subscribe({
      next: detail => {
        this.postingTaxCodeIds = [...new Set((detail.lines ?? [])
          .flatMap(line => line.taxComponents?.length
            ? line.taxComponents.map(component => Number(component.taxCodeId))
            : line.taxCodeId === null ? [] : [Number(line.taxCodeId)])
          .filter(id => isPositiveId(id)))];
        this.postingFields = [
          { key: 'journalId', label: 'Journal', type: 'select', required: true, optionSource: 'journals' },
          { key: 'accountingPeriodId', label: 'Accounting period', type: 'select', required: true, optionSource: 'periods' },
          { key: 'receivableAccountId', label: 'Receivable account', type: 'select', required: true, optionSource: 'accounts' },
          ...this.postingTaxCodeIds.map(id => ({
            key: `taxAccount_${id}`,
            label: `Tax account for code ${id}`,
            type: 'select' as const,
            required: true,
            optionSource: 'accounts' as const,
          })),
        ];
        this.form = {};
        this.postingLoading = false;
        this.loadOptions(POSTING_OPTIONS);
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not load sales invoice posting details.'));
        this.postingInvoiceId = null;
        this.postingLoading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  submitPost(): void {
    if (this.postingInvoiceId === null) return;
    const payload: SalesInvoicePostingPayload = {
      journalId: Number(this.form['journalId']),
      accountingPeriodId: Number(this.form['accountingPeriodId']),
      receivableAccountId: Number(this.form['receivableAccountId']),
      taxAccounts: this.postingTaxCodeIds.map(taxCodeId => ({
        taxCodeId,
        accountId: Number(this.form[`taxAccount_${taxCodeId}`]),
      } satisfies TaxAccountMapping)),
    };
    if (![payload.journalId, payload.accountingPeriodId, payload.receivableAccountId,
      ...payload.taxAccounts.map(mapping => mapping.accountId)].every(isPositiveId)) {
      this.error = 'Choose a journal, accounting period, receivable account, and all required tax accounts.';
      return;
    }
    const invoiceId = this.postingInvoiceId;
    this.saving = true;
    this.error = '';
    this.business.postSalesInvoice(invoiceId, payload).subscribe({
      next: () => {
        this.postingInvoiceId = null;
        this.saving = false;
        this.notifications.success('Sales invoice posted successfully.');
        this.loadRows();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not post this sales invoice.'));
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadOptions(sources: string[]): void {
    this.options = {};
    for (const source of sources) {
      this.optionData.getOptions(source).subscribe({
        next: options => {
          this.options = { ...this.options, [source]: options };
          this.changeDetector.markForCheck();
        },
        error: error => {
          this.error = '';
          this.notifications.error(errorMessage(error, `Could not load ${source} options.`));
          this.changeDetector.markForCheck();
        },
      });
    }
  }

  private loadCustomers(): void {
    this.api.get<unknown>('/api/v1/parties/', false).subscribe({
      next: result => {
        this.customers = Array.isArray(result) ? result.filter(isCustomerOption) : [];
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.notifications.error(errorMessage(error, 'Could not load invoice customer details.'));
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadRows(): void {
    this.loading = true;
    this.error = '';
    this.invoices.getPage(this.page, this.pageSize).subscribe({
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
        this.error = errorMessage(error, 'Could not load sales invoices.');
        this.rows = [];
        this.totalCount = 0;
        this.totalPages = 0;
        this.notifications.error(this.error);
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  onPageChange(change: PageChange): void {
    this.page = change.page;
    this.pageSize = change.pageSize;
    this.loadRows();
  }

  private loadRecord(): void {
    if (this.currentRecordId === null) {
      this.error = `A valid sales invoice ID is required to ${this.view === 'show' ? 'view' : 'edit'} this record.`;
      return;
    }
    this.loading = true;
    this.invoices.getById(this.currentRecordId).subscribe({
      next: invoice => {
        this.currentInvoice = invoice;
        if (this.view === 'show') {
          this.loading = false;
          this.changeDetector.markForCheck();
          return;
        }
        if (invoice.status !== 'Draft') {
          this.error = 'Only draft sales invoices can be edited.';
          this.loading = false;
          this.changeDetector.markForCheck();
          return;
        }
        if (!invoice.lines?.length) {
          this.error = 'This draft has no editable invoice lines.';
          this.loading = false;
          this.changeDetector.markForCheck();
          return;
        }
        this.form = {
          partyId: invoice.partyId,
          invoiceNumber: invoice.invoiceNumber,
          invoiceDate: invoice.invoiceDate,
          dueDate: invoice.dueDate,
          currencyCode: invoice.currencyCode,
          exchangeRate: invoice.exchangeRate,
        };
        this.documentLines = invoice.lines.map(line => ({
          accountId: line.accountId,
          taxCodeId: line.taxCodeId,
          taxCodeIds: line.taxComponents?.map(component => component.taxCodeId) ??
            (line.taxCodeId === null ? [] : [line.taxCodeId]),
          description: line.description,
          quantity: Number(line.quantity),
          unitPrice: Number(line.unitPrice),
        }));
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        const message = errorMessage(error, 'Could not load this sales invoice.');
        this.error = this.view === 'show' ? message : '';
        this.notifications.error(message);
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }
}

function newDocumentLine(): DocumentLineForm {
  return { accountId: null, taxCodeId: null, taxCodeIds: [], description: '', quantity: 1, unitPrice: 0 };
}

function selectedTaxCodeIds(line: DocumentLineForm): number[] {
  const ids = line.taxCodeIds?.length
    ? line.taxCodeIds
    : line.taxCodeId === null ? [] : [line.taxCodeId];
  return [...new Set(ids.map(Number).filter(isPositiveId))];
}

function toRecordId(params: ParamMap): number | null {
  const id = Number(params.get('recordId'));
  return isPositiveId(id) ? id : null;
}

function isPositiveId(value: number): boolean {
  return Number.isSafeInteger(value) && value > 0;
}

function isDateOnly(value: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const date = new Date(`${value}T00:00:00.000Z`);
  return !Number.isNaN(date.valueOf()) && date.toISOString().slice(0, 10) === value;
}

function isCustomerOption(value: unknown): value is CustomerOption {
  if (!value || typeof value !== 'object') return false;
  const row = value as Record<string, unknown>;
  return Number.isSafeInteger(row['id']) && typeof row['partyNo'] === 'string' &&
    typeof row['displayName'] === 'string' && row['isCustomer'] === true;
}
