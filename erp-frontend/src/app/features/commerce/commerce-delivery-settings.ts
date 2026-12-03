import { CommonModule } from '@angular/common';
import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { InputComponent } from '../../shared/components/input/input.component';
import { CommerceSettingsNav } from './commerce-settings-nav';
import { CommerceStoreSettingsBase } from './commerce-store-settings-base';

@Component({
  selector: 'commerce-delivery-settings',
  imports: [CommonModule, FormsModule, InputComponent, CommerceSettingsNav],
  host: { class: 'commerce-scope commerce-dashboard-scope' },
  styleUrls: ['../../shared/styles/feature-page.css', './commerce-dashboard.css'],
  templateUrl: './commerce-delivery-settings.html',
})
export class CommerceDeliverySettings extends CommerceStoreSettingsBase implements OnInit {
  deliveryMethodDraft = { name: '', charge: 0 };

  ngOnInit(): void {
    this.loadSettings();
  }

  addDeliveryMethod(): void {
    const name = this.deliveryMethodDraft.name.trim();
    const charge = Number(this.deliveryMethodDraft.charge);
    if (!name || !Number.isFinite(charge) || charge < 0 ||
        this.storeSettingsForm.deliveryMethods.some(method => method.name.toLowerCase() === name.toLowerCase())) return;
    this.storeSettingsForm.deliveryMethods = [...this.storeSettingsForm.deliveryMethods, { name, charge }];
    this.deliveryMethodDraft = { name: '', charge: 0 };
  }

  removeDeliveryMethod(index: number): void {
    if (this.storeSettingsForm.deliveryMethods.length <= 1) return;
    this.storeSettingsForm.deliveryMethods = this.storeSettingsForm.deliveryMethods
      .filter((_, itemIndex) => itemIndex !== index);
  }
}
