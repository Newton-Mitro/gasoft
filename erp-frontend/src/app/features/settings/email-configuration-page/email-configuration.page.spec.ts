import { ChangeDetectorRef } from '@angular/core';
import { of } from 'rxjs';
import { ApiService } from '../../../core/api.service';
import { FormValidationService } from '../../../shared/services/form-validation.service';
import { EmailConfigurationPageComponent } from './email-configuration.page';

describe('EmailConfigurationPageComponent', () => {
  it('updates tenant SMTP settings without returning or resubmitting the saved password', () => {
    const api = {
      get: vi.fn(() => of({
        smtpHost: 'smtp.example.com',
        smtpPort: 587,
        smtpUsername: 'mailer',
        fromEmail: 'finance@example.com',
        fromName: 'Finance',
        hasPassword: true,
      })),
      put: vi.fn(() => of(undefined)),
    } as unknown as ApiService;
    const changeDetector = { markForCheck: vi.fn() } as unknown as ChangeDetectorRef;
    const page = new EmailConfigurationPageComponent(api, changeDetector, new FormValidationService());

    page.ngOnInit();
    expect(page.smtpHost).toBe('smtp.example.com');
    expect(page.smtpPassword).toBe('');
    expect(page.hasPassword).toBe(true);

    page.smtpHost = 'smtp2.example.com';
    page.save();

    expect(api.put).toHaveBeenCalledWith(
      '/api/v1/settings/email',
      {
        smtpHost: 'smtp2.example.com',
        smtpPort: 587,
        smtpUsername: 'mailer',
        smtpPassword: null,
        fromEmail: 'finance@example.com',
        fromName: 'Finance',
        clearPassword: false,
      },
      false,
    );
    expect(page.saved).toBe(true);
    expect(page.hasPassword).toBe(true);
  });

  it('shows field-level errors and prevents saving invalid SMTP settings', () => {
    const api = {
      get: vi.fn(() => of({})),
      put: vi.fn(() => of(undefined)),
    } as unknown as ApiService;
    const changeDetector = { markForCheck: vi.fn() } as unknown as ChangeDetectorRef;
    const validation = new FormValidationService();
    const page = new EmailConfigurationPageComponent(api, changeDetector, validation);

    page.smtpHost = '';
    page.smtpPort = 70000;
    page.fromEmail = 'not-an-email';
    page.fromName = '';
    page.save();

    expect(api.put).not.toHaveBeenCalled();
    expect(validation.messagesFor('smtpHost')).toEqual(['Enter an SMTP host name.']);
    expect(validation.messagesFor('smtpPort')).toEqual(['Enter a port between 1 and 65535.']);
    expect(validation.messagesFor('fromEmail')).toEqual(['Enter a valid sender email address.']);
    expect(validation.messagesFor('fromName')).toEqual([
      'Enter a sender name of 1 to 200 characters without control characters.',
    ]);
  });

  it('requires an SMTP password when a username is configured without a saved password', () => {
    const api = {
      put: vi.fn(() => of(undefined)),
    } as unknown as ApiService;
    const changeDetector = { markForCheck: vi.fn() } as unknown as ChangeDetectorRef;
    const validation = new FormValidationService();
    const page = new EmailConfigurationPageComponent(api, changeDetector, validation);

    page.smtpHost = 'smtp.example.com';
    page.smtpPort = 587;
    page.smtpUsername = 'mailer';
    page.fromEmail = 'finance@example.com';
    page.fromName = 'Finance';
    page.save();

    expect(api.put).not.toHaveBeenCalled();
    expect(validation.messagesFor('smtpPassword')).toEqual([
      'Enter the SMTP password or clear the username and password.',
    ]);
  });
});
