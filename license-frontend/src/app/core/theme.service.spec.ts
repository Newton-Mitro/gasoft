import { TestBed } from '@angular/core/testing';
import { ThemeColor, ThemeService } from './theme.service';

describe('ThemeService', () => {
  beforeEach(() => {
    localStorage.removeItem('finora.themeMode');
    localStorage.removeItem('finora.themeColor');
    delete document.documentElement.dataset['theme'];
    delete document.documentElement.dataset['accent'];
    TestBed.configureTestingModule({ providers: [ThemeService] });
  });

  afterEach(() => TestBed.resetTestingModule());

  it('persists the selected mode and accent color on the document', () => {
    const theme = TestBed.inject(ThemeService);

    theme.setMode('dark');
    theme.setColor('ocean');

    expect(document.documentElement.dataset['theme']).toBe('dark');
    expect(document.documentElement.dataset['accent']).toBe('ocean');
    expect(localStorage.getItem('finora.themeMode')).toBe('dark');
    expect(localStorage.getItem('finora.themeColor')).toBe('ocean');
  });

  it('uses system mode and forest color by default and rejects unknown colors', () => {
    const theme = TestBed.inject(ThemeService);

    expect(theme.mode()).toBe('system');
    expect(theme.color()).toBe('forest');
    expect(() => theme.setColor('unknown' as ThemeColor)).toThrow('Unsupported theme color');
  });
});
