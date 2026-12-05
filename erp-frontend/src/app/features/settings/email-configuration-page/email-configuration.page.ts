import { ChangeDetectorRef, Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../../core/api.service';
import { FieldValidationDirective } from '../../../shared/directives/field-validation.directive';
import { FormValidationErrors, FormValidationService } from '../../../shared/services/form-validation.service';
import { errorMessage } from '../../../shared/utils/page-utils';
import { appBrandingConfig } from '../../../app-branding.config';

interface TenantEmailConfiguration {
  smtpHost: string;
  smtpPort: number;
  smtpUsername: string;
  fromEmail: string;
  fromName: string;
  hasPassword: boolean;
}

@Component({
  selector: 'app-email-configuration-page',
  imports: [FormsModule, FieldValidationDirective],
  templateUrl: './email-configuration.page.html',
  styleUrl: './email-configuration.page.css',
})
export class EmailConfigurationPageComponent implements OnInit {
  smtpHost = '';
  smtpPort = 587;
  smtpUsername = '';
  smtpPassword = '';
  fromEmail = '';
  fromName = appBrandingConfig.appName;
  hasPassword = false;
  clearPassword = false;
  loading = false;
  saving = false;
  error = '';
  saved = false;

  constructor(
    private readonly api: ApiService,
    private readonly changeDetector: ChangeDetectorRef,
    private readonly formValidation: FormValidationService,
  ) {}

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.formValidation.clear();
    this.loading = true;
    this.error = '';
    this.api.get<TenantEmailConfiguration>('/api/v1/settings/email', false).subscribe({
      next: result => {
        this.smtpHost = result.smtpHost;
        this.smtpPort = result.smtpPort;
        this.smtpUsername = result.smtpUsername;
        this.fromEmail = result.fromEmail;
        this.fromName = result.fromName;
        this.hasPassword = result.hasPassword;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = errorMessage(error, 'Could not load email configuration.');
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  save(): void {
    if (this.saving || this.loading) return;
    this.formValidation.clear();
    this.error = '';
    this.saved = false;
    const validationErrors = this.validateConfiguration();
    if (Object.keys(validationErrors).length) {
      this.formValidation.setErrors(validationErrors);
      this.changeDetector.markForCheck();
      return;
    }

    this.saving = true;
    this.api.put<void>(
      '/api/v1/settings/email',
      {
        smtpHost: this.smtpHost,
        smtpPort: this.smtpPort,
        smtpUsername: this.smtpUsername,
        smtpPassword: this.smtpPassword || null,
        fromEmail: this.fromEmail,
        fromName: this.fromName,
        clearPassword: this.clearPassword,
      },
      false,
    ).subscribe({
      next: () => {
        this.hasPassword = !!this.smtpPassword || (this.hasPassword && !this.clearPassword);
        this.smtpPassword = '';
        this.clearPassword = false;
        this.saving = false;
        this.saved = true;
        this.changeDetector.markForCheck();
      },
      error: error => {
        const unmatchedErrors = Object.values(this.formValidation.unmatchedErrors()).flat();
        this.error = Object.keys(this.formValidation.errors()).length
          ? unmatchedErrors.join(' ')
          : errorMessage(error, 'Could not save email configuration.');
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  onAuthenticationSettingsChanged(): void {
    this.formValidation.clearField('smtpPassword');
  }

  private validateConfiguration(): FormValidationErrors {
    const errors: FormValidationErrors = {};
    const smtpHost = this.smtpHost.trim();
    const smtpUsername = this.smtpUsername.trim();
    const fromEmail = this.fromEmail.trim();
    const fromName = this.fromName.trim();

    if (!smtpHost) errors['smtpHost'] = ['Enter an SMTP host name.'];
    else if (smtpHost.length > 253 || /[\s\p{Cc}]/u.test(smtpHost)) {
      errors['smtpHost'] = ['Enter a valid SMTP host name.'];
    }
    if (typeof this.smtpPort !== 'number' || !Number.isInteger(this.smtpPort) ||
      this.smtpPort < 1 || this.smtpPort > 65535) {
      errors['smtpPort'] = ['Enter a port between 1 and 65535.'];
    }
    if (smtpUsername.length > 200) {
      errors['smtpUsername'] = ['The SMTP username must be 200 characters or fewer.'];
    }
    if (this.smtpPassword.length > 1024) {
      errors['smtpPassword'] = ['The SMTP password must be 1024 characters or fewer.'];
    } else if (this.clearPassword && this.smtpPassword) {
      errors['smtpPassword'] = ['Enter a new password or choose to clear the saved password, not both.'];
    } else if (smtpUsername && !this.smtpPassword && (!this.hasPassword || this.clearPassword)) {
      errors['smtpPassword'] = ['Enter the SMTP password or clear the username and password.'];
    }
    if (fromEmail.length > 256 || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(fromEmail)) {
      errors['fromEmail'] = ['Enter a valid sender email address.'];
    }
    if (!fromName || fromName.length > 200 || /[\p{Cc}]/u.test(fromName)) {
      errors['fromName'] = ['Enter a sender name of 1 to 200 characters without control characters.'];
    }

    return errors;
  }
}
