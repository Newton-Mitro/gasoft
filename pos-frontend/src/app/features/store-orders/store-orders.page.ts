import { ChangeDetectionStrategy, ChangeDetectorRef, Component, OnInit, inject } from '@angular/core';
import { PosApiService, PosStoreOrder } from '../../core/pos-api.service';
import { PosAuthService } from '../../core/pos-auth.service';
import { PosNotificationService } from '../../core/pos-notification.service';
import { PosWorkspaceHeaderComponent } from '../../shared/pos-workspace-header.component';

const ORDER_PAGE_SIZE = 25;

@Component({
  selector: 'pos-store-orders-page',
  imports: [PosWorkspaceHeaderComponent],
  templateUrl: './store-orders.page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StoreOrdersPage implements OnInit {
  private readonly api = inject(PosApiService);
  private readonly auth = inject(PosAuthService);
  private readonly notifications = inject(PosNotificationService);
  private readonly changeDetector = inject(ChangeDetectorRef);

  orders: PosStoreOrder[] = [];
  viewingOrder: PosStoreOrder | null = null;
  loading = false;
  error = '';
  page = 1;
  totalCount = 0;
  totalPages = 0;
  updatingOrderId: number | null = null;

  ngOnInit(): void {
    this.loadPage(1);
  }

  get firstItem(): number {
    return this.totalCount === 0 ? 0 : (this.page - 1) * ORDER_PAGE_SIZE + 1;
  }

  get lastItem(): number {
    return Math.min(this.page * ORDER_PAGE_SIZE, this.totalCount);
  }

  nextAction(order: PosStoreOrder): { label: string; status: string; paymentReceived?: boolean } | null {
    if (order.status === 'PendingPayment' && order.paymentMethod === 'CashOnDelivery') {
      return {
        label: order.paymentStatus === 'Paid' ? 'Confirm order' : 'Collect & confirm',
        status: 'Confirmed',
        paymentReceived: true,
      };
    }
    if (order.status === 'Confirmed') return { label: 'Start processing', status: 'Processing' };
    if (order.status === 'Processing') return { label: 'Mark packed', status: 'Packed' };
    if (order.status === 'Packed') return { label: 'Mark shipped', status: 'Shipped' };
    if (order.status === 'Shipped') return { label: 'Mark delivered', status: 'Delivered' };
    return null;
  }

  displayOrderStatus(status: string): string {
    if (status === 'PaymentFailed') return 'Payment failed';
    if (status === 'PendingPayment') return 'Pending payment';
    return status;
  }

  isFailedOrder(order: PosStoreOrder): boolean {
    return order.status === 'PaymentFailed' ||
      order.paymentStatus.toLowerCase() === 'failed' ||
      order.paymentStatus.toLowerCase() === 'cancelled';
  }

  formattedDate(value: string): string {
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? value : new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' }).format(date);
  }

  formattedAmount(amount: number, currencyCode: string): string {
    return new Intl.NumberFormat(undefined, { style: 'currency', currency: currencyCode }).format(amount);
  }

  formatVariantOptions(options: Record<string, string> | null | undefined): string | null {
    if (!options) return null;
    const variants = Object.entries(options).map(([name, value]) => `${name}: ${value}`);
    return variants.length > 0 ? variants.join(' · ') : null;
  }

  showOrder(order: PosStoreOrder): void {
    this.viewingOrder = order;
  }

  closeOrder(): void {
    this.viewingOrder = null;
  }

  loadPage(page: number): void {
    const companyId = this.auth.companyId();
    if (!companyId || this.loading || this.updatingOrderId !== null) return;
    this.loading = true;
    this.error = '';
    this.api.loadStoreOrdersPage(companyId, page, ORDER_PAGE_SIZE).subscribe({
      next: result => {
        this.orders = result.items;
        this.page = result.page;
        this.totalCount = result.totalCount;
        this.totalPages = result.totalPages;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = error instanceof Error ? error.message : 'Store orders could not be loaded.';
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  updateStatus(order: PosStoreOrder): void {
    const action = this.nextAction(order);
    const companyId = this.auth.companyId();
    if (!action || !companyId || this.updatingOrderId !== null || this.loading) return;
    this.updatingOrderId = order.id;
    this.error = '';
    this.api.updateStoreOrderStatus(companyId, order.id, action.status, action.paymentReceived ?? false).subscribe({
      next: updated => {
        this.orders = this.orders.map(item => item.id === updated.id ? updated : item);
        this.updatingOrderId = null;
        this.notifications.success(`Order ${updated.orderNumber}: ${updated.status}.`);
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = error instanceof Error ? error.message : `Order ${order.orderNumber} could not be updated.`;
        this.updatingOrderId = null;
        this.changeDetector.markForCheck();
      },
    });
  }
}
