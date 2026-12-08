import { ComponentFixture, TestBed } from '@angular/core/testing';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { appBrandingConfig } from '../../../app-branding.config';
import { ApplicationSwitcherComponent } from './application-switcher.component';

describe('ApplicationSwitcherComponent', () => {
  let fixture: ComponentFixture<ApplicationSwitcherComponent>;

  afterEach(() => {
    fixture?.destroy();
    TestBed.resetTestingModule();
  });

  it('links to all apps and marks ERP as the current application', () => {
    fixture = TestBed.createComponent(ApplicationSwitcherComponent);
    fixture.detectChanges();

    const links = fixture.nativeElement.querySelectorAll('a') as NodeListOf<HTMLAnchorElement>;
    expect(Array.from(links, link => link.textContent?.trim())).toEqual([
      'EERP✓',
      'LLicense',
      'PPOS',
      'SStorefront',
    ]);
    expect(links[0].getAttribute('aria-current')).toBe('page');
    expect(links[1].href).toBe('http://localhost:14210/');
    expect(links[1].target).toBe('_blank');
    expect(links[1].rel).toContain('noopener');
  });

  it('replaces localhost app hosts with the current LAN host', () => {
    const originalUrl = appBrandingConfig.licenseAppUrl;
    appBrandingConfig.licenseAppUrl = 'http://localhost:14210';
    const originalWindow = window;
    vi.stubGlobal('window', {
      location: { hostname: '10.77.77.22', protocol: 'http:' },
    });

    try {
      fixture = TestBed.createComponent(ApplicationSwitcherComponent);
      fixture.detectChanges();
      const licenseLink = fixture.nativeElement.querySelectorAll('a')[1] as HTMLAnchorElement;
      expect(licenseLink.getAttribute('href')).toBe('http://10.77.77.22:14210');
    } finally {
      fixture.destroy();
      appBrandingConfig.licenseAppUrl = originalUrl;
      vi.stubGlobal('window', originalWindow);
    }
  });
});
