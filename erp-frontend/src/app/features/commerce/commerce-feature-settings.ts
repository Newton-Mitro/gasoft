import { CommonModule } from '@angular/common';
import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { InputComponent } from '../../shared/components/input/input.component';
import { CommerceSettingsNav } from './commerce-settings-nav';
import { CommerceStoreSettingsBase } from './commerce-store-settings-base';

@Component({
  selector: 'commerce-feature-settings',
  imports: [CommonModule, FormsModule, RouterLink, InputComponent, CommerceSettingsNav],
  host: { class: 'commerce-scope commerce-dashboard-scope' },
  styleUrls: ['../../shared/styles/feature-page.css', './commerce-dashboard.css'],
  templateUrl: './commerce-feature-settings.html',
})
export class CommerceFeatureSettings extends CommerceStoreSettingsBase implements OnInit {
  ngOnInit(): void {
    this.loadSettings();
  }
}
