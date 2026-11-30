import { TestBed } from '@angular/core/testing';
import { PosThemeColor, PosThemeService } from './pos-theme.service';

describe('PosThemeService', () => {
  beforeEach(() => {
    localStorage.removeItem('gasoft.themeMode');
    localStorage.removeItem('gasoft.themeColor');
    delete document.documentElement.dataset['theme'];
    delete document.documentElement.dataset['accent'];
    TestBed.configureTestingModule({ providers: [PosThemeService] });
  });

  afterEach(() => TestBed.resetTestingModule());

  it('persists display mode and accent color on the document', () => {
    const theme = TestBed.inject(PosThemeService);

    theme.setMode('dark');
    theme.setColor('ocean');

    expect(document.documentElement.dataset['theme']).toBe('dark');
    expect(document.documentElement.dataset['accent']).toBe('ocean');
    expect(localStorage.getItem('gasoft.themeMode')).toBe('dark');
    expect(localStorage.getItem('gasoft.themeColor')).toBe('ocean');
  });

  it('defaults to system mode and forest color and rejects unknown colors', () => {
    const theme = TestBed.inject(PosThemeService);

    expect(theme.mode()).toBe('system');
    expect(theme.color()).toBe('forest');
    expect(() => theme.setColor('unknown' as PosThemeColor)).toThrow('Unsupported theme color');
  });
});
