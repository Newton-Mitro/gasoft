import { computed, Injectable, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, tap } from 'rxjs';

export interface WorkspaceOption {
  tenantId: number;
  name: string;
}

interface LoginResponse {
  accessToken: string;
  tenantId: number;
  companyId: number;
  workspaceSlug: string;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly tokenKey = 'finora.license.accessToken';
  readonly accessToken = signal<string | null>(sessionStorage.getItem(this.tokenKey));
  readonly isAuthenticated = computed(() => this.accessToken() !== null);

  constructor(private readonly http: HttpClient) {}

  getSignInWorkspaces(email: string, password: string): Observable<WorkspaceOption[]> {
    return this.http.post<WorkspaceOption[]>('/api/v1/auth/workspaces', { email, password });
  }

  login(email: string, password: string, tenantId: number): Observable<LoginResponse> {
    return this.http.post<LoginResponse>('/api/v1/auth/token', { email, password, tenantId }).pipe(
      tap(result => {
        sessionStorage.setItem(this.tokenKey, result.accessToken);
        this.accessToken.set(result.accessToken);
      }),
    );
  }

  logout(): void {
    sessionStorage.removeItem(this.tokenKey);
    this.accessToken.set(null);
  }
}
