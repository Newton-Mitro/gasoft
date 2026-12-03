import { CommonModule } from '@angular/common';
import { Component, OnInit } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { CommercePageBase } from './commerce-page-base';
import { Invoice, Party } from './commerce-api.service';

@Component({
  selector: 'commerce-sales',
  imports: [CommonModule, RouterLink],
  host: { class: 'commerce-scope commerce-dashboard-scope' },
  styleUrls: ['../../shared/styles/feature-page.css', './commerce-dashboard.css'],
  templateUrl: './commerce-sales.html',
})
export class CommerceSales extends CommercePageBase implements OnInit {
  invoices: Invoice[] = [];
  parties: Party[] = [];

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loadPageData(
      company => forkJoin({
        invoices: this.api.getInvoices(company.id),
        customers: this.api.getCustomers(),
      }),
      result => {
        this.invoices = result.invoices;
        this.parties = result.customers;
      },
      'Could not load sales activity.',
    );
  }

  customerName(partyId: number): string {
    return this.parties.find(party => party.id === partyId)?.displayName ?? 'Customer';
  }

  statusClass(status: string): string {
    return status.toLowerCase().replace(/[^a-z0-9]+/g, '-');
  }
}
