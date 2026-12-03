import { ChangeDetectorRef, Component, OnDestroy, OnInit, inject } from '@angular/core';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { combineLatest, Subscription } from 'rxjs';
import { FormsModule } from '@angular/forms';
import { errorMessage } from '../../../../shared/utils/page-utils';
import { RecordFormComponent } from '../../../../shared/components/record-form/record-form.component';
import { PageChange, PaginationComponent } from '../../../../shared/components/pagination/pagination.component';
import { Choice, Field, RecordFormMode } from '../../../../shared/models/shared.models';
import { OptionDataService } from '../../../../shared/data/option-data.service';
import { CostingMethod, Item, ItemPayload, ItemVariantOption } from '../item.model';
import { ItemService } from '../item.service';
import { NotificationService } from '../../../../shared/services/notification.service';

const COSTING_METHODS: Choice[] = ['FIFO', 'AVCO'].map(value => ({ label: value, value }));

@Component({
  selector: 'app-items-page',
  imports: [RouterLink, FormsModule, RecordFormComponent, PaginationComponent],
  templateUrl: './items.page.html',
  styleUrls: ['../../../../shared/styles/feature-page.css', './items.page.css'],
})
export class ItemsPageComponent implements OnInit, OnDestroy {
  readonly notifications = inject(NotificationService);
  readonly pageKey = 'items';
  readonly title = 'Inventory items';
  readonly description = 'Maintain inventory items and their selling prices for this company.';
  readonly fields: Field[] = [
    { key: 'name', label: 'Item name', required: true },
    { key: 'sku', label: 'SKU', required: true },
    { key: 'categoryId', label: 'Category', type: 'select', required: true, optionSource: 'categories' },
    { key: 'taxCategoryId', label: 'Tax class', type: 'select', required: true, optionSource: 'taxCategories' },
    { key: 'baseUnitCode', label: 'Base unit', type: 'select', required: true, optionSource: 'units' },
    { key: 'costingMethod', label: 'Costing method', type: 'select', required: true, options: COSTING_METHODS },
    { key: 'unitSellingPrice', label: 'Selling price (company functional currency)', type: 'number', min: 0, step: 0.000001 },
    { key: 'description', label: 'Description', type: 'textarea', maxLength: 2000 },
  ];
  readonly indexPath = '/inventory/items';
  rows: Item[] = [];
  itemDetails: Item | null = null;
  totalCount = 0;
  page = 1;
  pageSize = 25;
  totalPages = 0;
  search = '';
  selectedCategoryId: number | null = null;
  form: Record<string, unknown> = {};
  options: Record<string, Choice[]> = {};
  loading = false;
  saving = false;
  error = '';
  imageError = '';
  selectedImage: File | null = null;
  variantDrafts: Array<{ name: string; values: string }> = [];
  private selectedImagePreview: string | null = null;
  view: 'index' | 'create' | 'edit' | 'details' = 'index';
  private routeSubscription?: Subscription;
  private currentRecordId: number | null = null;

  constructor(
    private readonly route: ActivatedRoute,
    private readonly router: Router,
    private readonly items: ItemService,
    private readonly optionData: OptionDataService,
    private readonly changeDetector: ChangeDetectorRef,
  ) {}

  ngOnInit(): void {
    this.routeSubscription = combineLatest([this.route.data, this.route.paramMap]).subscribe(([data, params]) => {
      const view = data['view'];
      this.view = view === 'create' || view === 'edit' || view === 'details' ? view : 'index';
      this.currentRecordId = toRecordId(params);
      this.error = '';
      if (this.view === 'create') {
        this.itemDetails = null;
        this.clearImageSelection();
        this.form = {};
        this.variantDrafts = [];
        this.loadOptions(['categories', 'taxCategories', 'units']);
      } else if (this.view === 'edit') {
        this.loadOptions(['categories', 'taxCategories', 'units']);
        this.loadRecord();
      } else if (this.view === 'details') {
        this.clearImageSelection();
        this.loadOptions(['categories', 'taxCategories']);
        this.loadRecord();
      } else {
        this.itemDetails = null;
        this.clearImageSelection();
        this.loadOptions(['categories']);
        this.loadRows();
      }
    });
  }

  ngOnDestroy(): void {
    this.routeSubscription?.unsubscribe();
    this.revokeImagePreview();
  }

  get formMode(): RecordFormMode {
    return this.view === 'edit' ? 'edit' : 'create';
  }

  get imagePreviewUrl(): string | null {
    return this.selectedImagePreview ?? this.itemDetails?.imageUrl ?? null;
  }

  get draftItemName(): string {
    const name = this.form['name'];
    return typeof name === 'string' ? name : '';
  }

  get draftImageAlt(): string {
    return this.draftItemName || 'Product image';
  }

  get draftImageInitial(): string {
    return this.draftItemName.charAt(0).toUpperCase() || 'P';
  }

  setFormValue(key: string, value: unknown): void {
    this.form[key] = value;
  }

  onImageSelected(event: Event): void {
    const input = event.target;
    if (!(input instanceof HTMLInputElement)) return;
    this.imageError = '';
    const image = input.files?.[0] ?? null;
    if (!image) return;
    if (!['image/jpeg', 'image/png', 'image/webp'].includes(image.type) || image.size > 5 * 1024 * 1024) {
      this.selectedImage = null;
      this.revokeImagePreview();
      this.imageError = 'Choose a JPEG, PNG, or WebP image no larger than 5 MB.';
      input.value = '';
      return;
    }
    this.selectedImage = image;
    this.revokeImagePreview();
    this.selectedImagePreview = URL.createObjectURL(image);
  }

  submit(): void {
    const costingMethod = this.form['costingMethod'];
    if (costingMethod !== 'FIFO' && costingMethod !== 'AVCO') {
      this.error = 'Choose a valid costing method.';
      return;
    }
    const rawSellingPrice = this.form['unitSellingPrice'];
    const unitSellingPrice =
      rawSellingPrice === null || rawSellingPrice === undefined || rawSellingPrice === ''
        ? null
        : Number(rawSellingPrice);
    if (
      unitSellingPrice !== null &&
      (!Number.isFinite(unitSellingPrice) ||
        unitSellingPrice < 0 ||
        Number(unitSellingPrice.toFixed(6)) !== unitSellingPrice)
    ) {
      this.error = 'Enter a selling price with up to 6 decimal places, or leave it blank.';
      return;
    }
    const payload: ItemPayload = {
      categoryId: Number(this.form['categoryId']),
      taxCategoryId: Number(this.form['taxCategoryId']),
      sku: String(this.form['sku'] ?? '').trim(),
      name: String(this.form['name'] ?? '').trim(),
      description: String(this.form['description'] ?? '').trim() || null,
      baseUnitCode: String(this.form['baseUnitCode'] ?? ''),
      costingMethod: costingMethod as CostingMethod,
      unitSellingPrice,
      variantOptions: this.variantDrafts
        .map(option => ({
          name: option.name.trim(),
          values: option.values.split(',').map(value => value.trim()).filter(Boolean),
        }))
        .filter(option => option.name || option.values.length),
    };
    if (payload.variantOptions.some(option => !option.name || option.values.length === 0)) {
      this.error = 'Each variant option needs a name and at least one value.';
      return;
    }
    if (!Number.isSafeInteger(payload.categoryId) || payload.categoryId < 1) {
      this.error = 'Choose a valid item category.';
      return;
    }

    let request;
    if (this.view === 'edit') {
      if (this.currentRecordId === null) {
        this.error = 'A valid item ID is required to update this record.';
        return;
      }
      request = this.items.update(this.currentRecordId, payload);
    } else {
      request = this.items.create(payload);
    }

    this.saving = true;
    this.error = '';
    const wasEditing = this.view === 'edit';
    request.subscribe({
      next: item => this.saveImageAndFinish(item, wasEditing),
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not save this inventory item.'));
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  closeForm(): void {
    void this.router.navigateByUrl(this.indexPath);
  }

  addVariantOption(): void {
    this.variantDrafts = [...this.variantDrafts, { name: '', values: '' }];
  }

  removeVariantOption(index: number): void {
    this.variantDrafts = this.variantDrafts.filter((_, optionIndex) => optionIndex !== index);
  }

  onPageChange(change: PageChange): void {
    this.page = change.page;
    this.pageSize = change.pageSize;
    this.loadRows();
  }

  applyFilters(): void {
    this.page = 1;
    this.loadRows();
  }

  clearFilters(): void {
    this.search = '';
    this.selectedCategoryId = null;
    this.applyFilters();
  }

  get hasActiveFilters(): boolean {
    return !!this.search.trim() || this.selectedCategoryId !== null;
  }

  getCategoryName(categoryId: number): string {
    return this.options['categories']?.find(choice => Number(choice.value) === categoryId)?.label
      ?? String(categoryId);
  }

  getTaxCategoryName(taxCategoryId: number): string {
    return this.options['taxCategories']?.find(choice => Number(choice.value) === taxCategoryId)?.label
      ?? String(taxCategoryId);
  }

  private loadOptions(sources: string[] = ['categories', 'units']): void {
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

  private loadRows(): void {
    this.loading = true;
    this.items.getPage(this.page, this.pageSize, this.search, this.selectedCategoryId).subscribe({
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
        this.notifications.error(errorMessage(error, 'Could not load inventory items.'));
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadRecord(): void {
    if (this.currentRecordId === null) {
      this.error = this.view === 'details'
        ? 'A valid item ID is required to view this record.'
        : 'A valid item ID is required to edit this record.';
      return;
    }
    this.itemDetails = null;
    this.loading = true;
    this.items.getById(this.currentRecordId).subscribe({
      next: item => {
        this.itemDetails = item;
        this.form = {
          categoryId: item.categoryId,
          taxCategoryId: item.taxCategoryId,
          sku: item.sku,
          name: item.name,
          description: item.description ?? '',
          baseUnitCode: item.baseUnitCode,
          costingMethod: item.costingMethod,
          unitSellingPrice: item.unitSellingPrice,
        };
        this.variantDrafts = (item.variantOptions ?? []).map(option => ({
          name: option.name,
          values: option.values.join(', '),
        }));
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not load this inventory item.'));
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private saveImageAndFinish(item: Item, wasEditing: boolean): void {
    if (!this.selectedImage) {
      this.finishSave(wasEditing);
      return;
    }

    this.items.uploadImage(item.id, this.selectedImage).subscribe({
      next: () => this.finishSave(wasEditing),
      error: error => {
        this.saving = false;
        this.notifications.error(
          `The item was saved, but its image could not be uploaded: ${errorMessage(error, 'Please try again.')}`,
        );
        void this.router.navigateByUrl(`${this.indexPath}/${item.id}/edit`);
        this.changeDetector.markForCheck();
      },
    });
  }

  private finishSave(wasEditing: boolean): void {
    this.saving = false;
    this.notifications.success(`${this.title} ${wasEditing ? 'updated' : 'created'} successfully.`);
    void this.router.navigateByUrl(this.indexPath);
  }

  private clearImageSelection(): void {
    this.selectedImage = null;
    this.imageError = '';
    this.revokeImagePreview();
  }

  private revokeImagePreview(): void {
    if (this.selectedImagePreview) URL.revokeObjectURL(this.selectedImagePreview);
    this.selectedImagePreview = null;
  }

  formatSellingPrice(item: Item): string {
    if (item.unitSellingPrice === null) return 'Not set';
    const currencyCode = item.sellingPriceCurrencyCode;
    if (!currencyCode) return String(item.unitSellingPrice);
    return new Intl.NumberFormat(undefined, {
      style: 'currency',
      currency: currencyCode,
    }).format(item.unitSellingPrice);
  }
}

function toRecordId(params: ParamMap): number | null {
  const id = Number(params.get('recordId'));
  return Number.isSafeInteger(id) && id > 0 ? id : null;
}
