import { TestBed } from '@angular/core/testing';
import { ThemeService } from './theme.service';

describe('ThemeService persistence', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
  });

  it('saves selected mode and color and restores them on startup', () => {
    const theme = TestBed.inject(ThemeService);
    theme.setMode('dark');
    theme.setColor('ocean');

    expect(localStorage.getItem('gasoft.themeMode')).toBe('dark');
    expect(localStorage.getItem('gasoft.themeColor')).toBe('ocean');

    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});
    const restoredTheme = TestBed.inject(ThemeService);

    expect(restoredTheme.mode()).toBe('dark');
    expect(restoredTheme.color()).toBe('ocean');
  });
});
