import { ChangeDetectorRef, DestroyRef, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Observable, map, switchMap, throwError } from 'rxjs';
import { HotToastService } from '@ngxpert/hot-toast';
import { AuthService } from '../../core/auth.service';
import { apiErrorMessage } from './api-error';
import { CommerceApiService, Company } from './commerce-api.service';

export abstract class CommercePageBase {
  readonly auth = inject(AuthService);
  protected readonly api = inject(CommerceApiService);
  protected readonly toast = inject(HotToastService);
  protected readonly changeDetector = inject(ChangeDetectorRef);
  private readonly destroyRef = inject(DestroyRef);

  company: Company | null = null;
  loading = true;
  error = '';

  protected loadPageData<T>(
    loadData: (company: Company) => Observable<T>,
    onLoaded: (data: T) => void,
    fallbackError: string,
  ): void {
    this.loading = true;
    this.error = '';
    this.api.getCompanies().pipe(
      switchMap(companies => {
        const selected = companies.find(company => company.id === this.auth.companyId()) ?? companies[0];
        if (!selected) return throwError(() => new Error('Your workspace does not have a company set up yet.'));
        this.auth.updateCompanyId(selected.id);
        return this.api.getCompany(selected.id).pipe(
          switchMap(company => loadData(company).pipe(map(data => ({ company, data })))),
        );
      }),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe({
      next: ({ company, data }) => {
        this.company = company;
        onLoaded(data);
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = apiErrorMessage(error, fallbackError);
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }
}
