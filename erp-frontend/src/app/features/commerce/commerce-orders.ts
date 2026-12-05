import { CommonModule } from '@angular/common';
import { Component, ElementRef, inject, OnInit, ViewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { appBrandingConfig } from '../../app-branding.config';
import { PageChange, PaginationComponent } from '../../shared/components/pagination/pagination.component';
import { NotificationService } from '../../shared/services/notification.service';
import { apiErrorMessage } from './api-error';
import { CommerceOrder, CommerceStoreSettings } from './commerce-api.service';
import { CommercePageBase } from './commerce-page-base';

@Component({
  selector: 'commerce-orders',
  imports: [CommonModule, PaginationComponent, RouterLink],
  host: { class: 'commerce-scope commerce-dashboard-scope' },
  styleUrls: ['../../shared/styles/feature-page.css', './commerce-dashboard.css', './commerce-orders.css'],
  templateUrl: './commerce-orders.html',
})
export class CommerceOrders extends CommercePageBase implements OnInit {
  @ViewChild('orderDetailDialog') private orderDetailDialog!: ElementRef<HTMLDialogElement>;

  private readonly notifications = inject(NotificationService);

  orders: CommerceOrder[] = [];
  selectedOrder: CommerceOrder | null = null;
  storeSettings: CommerceStoreSettings | null = null;
  totalOrderCount = 0;
  orderPage = 1;
  orderPageSize = 25;
  orderTotalPages = 0;
  ordersLoading = false;
  ordersError = '';
  saving = false;

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loadPageData(
      company => this.api.getCommerceStoreSettings(company.id),
      settings => {
        this.storeSettings = settings;
        if (this.company) this.loadOrdersPage(this.company.id);
      },
      'Could not load commerce orders.',
    );
  }

  get storefrontUrl(): string {
    const slug = this.storeSettings?.storeSlug ?? '';
    return slug
      ? `${appBrandingConfig.commerceAppUrl.replace(/\/+$/, '')}/shop/${encodeURIComponent(slug)}`
      : '';
  }

  nextOrderStatus(order: CommerceOrder): string | null {
    if (order.status === 'PendingPayment' && order.paymentMethod === 'CashOnDelivery') return 'Confirmed';
    if (order.status === 'Confirmed') return 'Processing';
    if (order.status === 'Processing') return 'Packed';
    if (order.status === 'Packed') return 'Shipped';
    if (order.status === 'Shipped') return 'Delivered';
    return null;
  }

  openOrderDetails(order: CommerceOrder): void {
    this.selectedOrder = order;
    this.orderDetailDialog.nativeElement.showModal();
  }

  closeOrderDetails(): void {
    this.orderDetailDialog.nativeElement.close();
  }

  cancelOrderDetails(event: Event): void {
    event.preventDefault();
    this.closeOrderDetails();
  }

  onOrderDetailsClosed(): void {
    this.selectedOrder = null;
    this.changeDetector.markForCheck();
  }

  async advanceOrder(order: CommerceOrder): Promise<void> {
    const companyId = this.company?.id;
    const nextStatus = this.nextOrderStatus(order);
    if (!companyId || order.id === undefined || !nextStatus) return;
    const isCashOnDelivery = nextStatus === 'Confirmed' && order.paymentMethod === 'CashOnDelivery';
    const confirmed = await this.notifications.confirm({
      title: isCashOnDelivery
        ? 'Confirm cash collection?'
        : nextStatus === 'Processing'
          ? 'Start processing this order?'
          : `Move order to ${nextStatus}?`,
      text: isCashOnDelivery
        ? 'Confirm you collected the cash on delivery. The order will be marked paid and ready for processing.'
        : nextStatus === 'Processing'
          ? 'Processing posts the sale and reduces inventory.'
          : `The order status will change to ${nextStatus}.`,
      confirmButtonText: isCashOnDelivery ? 'Confirm payment' : nextStatus === 'Processing' ? 'Start processing' : `Mark ${nextStatus}`,
      confirmButtonVariant: nextStatus === 'Processing' ? 'warning' : 'primary',
      icon: nextStatus === 'Processing' ? 'warning' : 'question',
    });
    if (!confirmed) return;
    this.saving = true;
    this.api.updateCommerceOrderStatus(companyId, order.id, nextStatus, isCashOnDelivery).subscribe({
      next: () => {
        this.saving = false;
        this.toast.success(`Order moved to ${nextStatus}.`, { className: 'app-toast app-toast-success' });
        this.loadOrdersPage(companyId);
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        this.toast.error(apiErrorMessage(error, 'Could not fulfill this order.'), { className: 'app-toast app-toast-error' });
        this.changeDetector.markForCheck();
      },
    });
  }

  orderItemsSummary(order: CommerceOrder): string {
    return order.lines.map(line => {
      const options = Object.entries(line.variantOptions ?? {})
        .map(([name, value]) => `${name}: ${value}`)
        .join(', ');
      return `${line.name}${options ? ` (${options})` : ''} × ${line.quantity}`;
    }).join('; ');
  }

  onOrderPageChange(change: PageChange): void {
    if (!this.company) return;
    this.orderPage = change.page;
    this.orderPageSize = change.pageSize;
    this.loadOrdersPage(this.company.id);
  }

  statusClass(status: string): string {
    return status.toLowerCase().replace(/[^a-z0-9]+/g, '-');
  }

  private loadOrdersPage(companyId: number): void {
    this.ordersLoading = true;
    this.ordersError = '';
    this.api.getCommerceOrdersPage(companyId, this.orderPage, this.orderPageSize).subscribe({
      next: result => {
        this.orders = result.items;
        this.orderPage = result.page;
        this.orderPageSize = result.pageSize;
        this.totalOrderCount = result.totalCount;
        this.orderTotalPages = result.totalPages;
        this.ordersLoading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.orders = [];
        this.totalOrderCount = 0;
        this.orderTotalPages = 0;
        this.ordersLoading = false;
        this.ordersError = apiErrorMessage(error, 'Could not load store orders.');
        this.changeDetector.markForCheck();
      },
    });
  }
}
