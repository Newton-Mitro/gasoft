import { DOCUMENT } from '@angular/common';
import { Injectable, inject, signal } from '@angular/core';

export type PosThemeMode = 'light' | 'dark' | 'system';
export type PosThemeColor = 'forest' | 'ocean' | 'violet' | 'amber' | 'rose';

export interface PosThemeColorOption {
  id: PosThemeColor;
  label: string;
}

const MODE_STORAGE_KEY = 'gasoft.themeMode';
const COLOR_STORAGE_KEY = 'gasoft.themeColor';

export const POS_THEME_COLORS: PosThemeColorOption[] = [
  { id: 'forest', label: 'Forest' },
  { id: 'ocean', label: 'Ocean' },
  { id: 'violet', label: 'Violet' },
  { id: 'amber', label: 'Amber' },
  { id: 'rose', label: 'Rose' },
];

@Injectable({ providedIn: 'root' })
export class PosThemeService {
  readonly mode = signal<PosThemeMode>(readMode());
  readonly color = signal<PosThemeColor>(readColor());
  readonly colors = POS_THEME_COLORS;
  private readonly document = inject(DOCUMENT);
  private readonly colorScheme = typeof window.matchMedia === 'function'
    ? window.matchMedia('(prefers-color-scheme: dark)')
    : null;

  constructor() {
    this.apply();
    this.colorScheme?.addEventListener('change', () => {
      if (this.mode() === 'system') this.apply();
    });
  }

  setMode(mode: PosThemeMode): void {
    this.mode.set(mode);
    localStorage.setItem(MODE_STORAGE_KEY, mode);
    this.apply();
  }

  setColor(color: PosThemeColor): void {
    if (!POS_THEME_COLORS.some(option => option.id === color)) {
      throw new Error(`Unsupported theme color: ${color}`);
    }
    this.color.set(color);
    localStorage.setItem(COLOR_STORAGE_KEY, color);
    this.apply();
  }

  private apply(): void {
    const resolvedMode = this.mode() === 'system'
      ? this.colorScheme?.matches ? 'dark' : 'light'
      : this.mode();
    this.document.documentElement.dataset['theme'] = resolvedMode;
    this.document.documentElement.dataset['accent'] = this.color();
  }
}

function readMode(): PosThemeMode {
  const stored = localStorage.getItem(MODE_STORAGE_KEY);
  return stored === 'light' || stored === 'dark' || stored === 'system' ? stored : 'system';
}

function readColor(): PosThemeColor {
  const stored = localStorage.getItem(COLOR_STORAGE_KEY);
  return POS_THEME_COLORS.some(option => option.id === stored) ? stored as PosThemeColor : 'forest';
}
