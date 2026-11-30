import { HttpErrorResponse } from '@angular/common/http';

export function apiErrorMessage(error: unknown, fallback: string): string {
  if (error instanceof HttpErrorResponse) {
    const body = error.error as { detail?: unknown; title?: unknown; error?: unknown; errors?: unknown } | null;
    if (typeof body?.detail === 'string') return body.detail;
    if (typeof body?.error === 'string') return body.error;
    if (typeof body?.title === 'string' && body.title !== 'One or more validation errors occurred.') return body.title;
    if (body?.errors && typeof body.errors === 'object') {
      const messages = Object.values(body.errors).flatMap(value => Array.isArray(value) ? value : []);
      if (messages.every(value => typeof value === 'string') && messages.length) return messages.join(' ');
    }
    if (error.status === 0) return 'Cannot reach the Gasoft API. Check that the API is running.';
    if (error.status >= 500) return 'The server could not complete this request. Please try again.';
  }
  return fallback;
}
