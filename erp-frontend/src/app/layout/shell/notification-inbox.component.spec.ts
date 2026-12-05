import { NotificationInboxService } from './notification-inbox.service';
import { NotificationInboxComponent } from './notification-inbox.component';

describe('NotificationInboxComponent', () => {
  it('closes the inbox and marks unread notifications read when opened', () => {
    const inbox = {
      refreshCount: vi.fn(),
      markRead: vi.fn(),
    } as unknown as NotificationInboxService;
    const component = new NotificationInboxComponent(inbox);

    component.open = true;
    component.openNotification(7, null);

    expect(component.open).toBe(false);
    expect(inbox.markRead).toHaveBeenCalledWith(7);
    component.ngOnDestroy();
  });

  it('does not re-mark a read notification when opened', () => {
    const inbox = {
      refreshCount: vi.fn(),
      markRead: vi.fn(),
    } as unknown as NotificationInboxService;
    const component = new NotificationInboxComponent(inbox);

    component.openNotification(8, '2026-01-02T03:04:05Z');

    expect(inbox.markRead).not.toHaveBeenCalled();
    component.ngOnDestroy();
  });
});
