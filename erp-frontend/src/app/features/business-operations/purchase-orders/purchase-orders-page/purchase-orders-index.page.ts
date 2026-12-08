import { ChangeDetectorRef, Component, ElementRef, ViewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { ApiService } from '../../../../core/api.service';
import { AuthService } from '../../../../core/auth.service';
import { CompanyService } from '../../../settings/company/company.service';
import { InputComponent } from '../../../../shared/components/input/input.component';
import { PaginationComponent } from '../../../../shared/components/pagination/pagination.component';
import { OptionDataService } from '../../../../shared/data/option-data.service';
import { SearchableSelectDirective } from '../../../../shared/directives/searchable-select.directive';
import { PurchaseOrdersService } from '../purchase-orders.service';
import { PurchaseOrder } from '../purchase-orders.model';
import { PurchaseOrdersPageBase } from './purchase-orders-page.base';

@Component({
  selector: 'app-purchase-orders-index-page',
  imports: [FormsModule, PaginationComponent, SearchableSelectDirective, InputComponent],
  templateUrl: './purchase-orders-index.page.html',
  styleUrls: ['../../../../shared/styles/feature-page.css', './purchase-orders.page.css'],
})
export class PurchaseOrdersIndexPageComponent extends PurchaseOrdersPageBase {
  @ViewChild('purchaseOrderDetailsDialog')
  private purchaseOrderDetailsDialog!: ElementRef<HTMLDialogElement>;

  constructor(
    service: PurchaseOrdersService,
    options: OptionDataService,
    api: ApiService,
    auth: AuthService,
    company: CompanyService,
    private readonly detector: ChangeDetectorRef,
    route: ActivatedRoute,
    router: Router,
  ) {
    super(service, options, api, auth, company, detector, route, router);
  }

  openOrderDetails(order: PurchaseOrder): void {
    this.selectedOrderId = order.id;
    this.receiveLineId = null;
    this.error = '';
    this.success = '';
    const dialog = this.purchaseOrderDetailsDialog.nativeElement;
    if (!dialog.open) dialog.showModal();
  }

  closeOrderDetails(): void {
    if (this.purchaseOrderDetailsDialog.nativeElement.open) {
      this.purchaseOrderDetailsDialog.nativeElement.close();
    }
  }

  cancelOrderDetails(event: Event): void {
    event.preventDefault();
    this.closeOrderDetails();
  }

  onOrderDetailsDialogClick(event: MouseEvent): void {
    if (event.target === event.currentTarget) this.closeOrderDetails();
  }

  onOrderDetailsClosed(): void {
    this.cancelReceive();
    this.detector.markForCheck();
  }
}
