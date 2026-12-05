import { Injectable } from '@angular/core';

interface ConfirmationOptions {
  title: string;
  text: string;
  confirmButtonText: string;
  cancelButtonText: string;
  confirmButtonVariant?: 'primary' | 'danger';
}

@Injectable({ providedIn: 'root' })
export class StoreNotificationService {
  private async loadSweetAlert() {
    const [, sweetAlert] = await Promise.all([
      import('sweetalert2/dist/sweetalert2.min.css'),
      import('sweetalert2/dist/sweetalert2.esm.all.js'),
    ]);
    return sweetAlert.default;
  }

  confirm(options: ConfirmationOptions): Promise<boolean> {
    const variant = options.confirmButtonVariant ?? 'primary';
    return this.loadSweetAlert().then(Swal => Swal.fire({
      title: options.title,
      text: options.text,
      icon: 'warning',
      showCancelButton: true,
      confirmButtonText: options.confirmButtonText,
      cancelButtonText: options.cancelButtonText,
      reverseButtons: true,
      focusCancel: true,
      buttonsStyling: false,
      customClass: {
        popup: 'store-swal-popup',
        title: 'store-swal-title',
        confirmButton: `store-swal-confirm store-swal-confirm-${variant}`,
        cancelButton: 'store-swal-cancel',
      },
    }).then(result => result.isConfirmed));
  }
}
