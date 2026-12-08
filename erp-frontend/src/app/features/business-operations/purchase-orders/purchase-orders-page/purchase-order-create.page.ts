import { ChangeDetectorRef, Component } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { ApiService } from '../../../../core/api.service';
import { AuthService } from '../../../../core/auth.service';
import { CompanyService } from '../../../settings/company/company.service';
import { InputComponent } from '../../../../shared/components/input/input.component';
import { OptionDataService } from '../../../../shared/data/option-data.service';
import { FieldValidationDirective } from '../../../../shared/directives/field-validation.directive';
import { SearchableSelectDirective } from '../../../../shared/directives/searchable-select.directive';
import { PurchaseOrdersService } from '../purchase-orders.service';
import { PurchaseOrdersPageBase } from './purchase-orders-page.base';

@Component({
  selector: 'app-purchase-order-create-page',
  imports: [FormsModule, FieldValidationDirective, SearchableSelectDirective, InputComponent],
  templateUrl: './purchase-order-form.page.html',
  styleUrls: ['../../../../shared/styles/feature-page.css', './purchase-orders.page.css'],
})
export class PurchaseOrderCreatePageComponent extends PurchaseOrdersPageBase {
  constructor(
    service: PurchaseOrdersService,
    options: OptionDataService,
    api: ApiService,
    auth: AuthService,
    company: CompanyService,
    changeDetector: ChangeDetectorRef,
    route: ActivatedRoute,
    router: Router,
  ) {
    super(service, options, api, auth, company, changeDetector, route, router);
  }
}
