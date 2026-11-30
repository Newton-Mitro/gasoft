import { Injectable, inject } from '@angular/core';
import { HotToastService } from '@ngxpert/hot-toast';

interface ConfirmationOptions {
  title: string;
  text: string;
  confirmButtonText: string;
  cancelButtonText: string;
  confirmButtonVariant?: 'primary' | 'danger';
}

@Injectable({ providedIn: 'root' })
export class PosNotificationService {
  private readonly toast = inject(HotToastService);

  private async loadSweetAlert() {
    const [, sweetAlert] = await Promise.all([
      import('sweetalert2/dist/sweetalert2.min.css'),
      import('sweetalert2/dist/sweetalert2.esm.all.js'),
    ]);
    return sweetAlert.default;
  }

  success(message: string): void {
    this.toast.success(message, { className: 'pos-toast pos-toast-success' });
  }

  info(message: string): void {
    this.toast.info(message, { className: 'pos-toast pos-toast-info' });
  }

  confirm(options: ConfirmationOptions): Promise<boolean> {
    const confirmButtonVariant = options.confirmButtonVariant ?? 'primary';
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
        popup: 'pos-swal-popup',
        title: 'pos-swal-title',
        confirmButton: `pos-swal-confirm pos-swal-confirm-${confirmButtonVariant}`,
        cancelButton: 'pos-swal-cancel',
      },
    }).then(result => result.isConfirmed));
  }
}
