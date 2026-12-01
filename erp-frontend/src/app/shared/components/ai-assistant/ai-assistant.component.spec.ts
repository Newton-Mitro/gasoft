import { HttpErrorResponse } from '@angular/common/http';
import { of, Subject, throwError } from 'rxjs';
import { AiAssistantComponent } from './ai-assistant.component';

describe('AiAssistantComponent', () => {
  let assistant: {
    getStatus: ReturnType<typeof vi.fn>;
    send: ReturnType<typeof vi.fn>;
  };
  let component: AiAssistantComponent;

  beforeEach(() => {
    assistant = {
      getStatus: vi.fn(() => of({ isAvailable: true })),
      send: vi.fn(() => of({ content: 'Cash increased.', sources: [] })),
    };
    component = new AiAssistantComponent(assistant as never);
  });

  it('sends an ephemeral question and displays the answer with its sources', () => {
    component.ngOnInit();
    component.hasAcknowledgedProviderData = true;
    component.draft = 'How did cash change?';

    component.send();

    expect(assistant.send).toHaveBeenCalledWith(
      [{ role: 'user', content: 'How did cash change?' }],
      true,
    );
    expect(component.messages).toEqual([
      { role: 'user', content: 'How did cash change?' },
      { role: 'assistant', content: 'Cash increased.', sources: [] },
    ]);
  });

  it('keeps the draft and reports provider errors without adding a failed turn', () => {
    assistant.send.mockReturnValue(throwError(() => new HttpErrorResponse({
      status: 503,
      error: { detail: 'The AI provider is currently unavailable.' },
    })));
    component.ngOnInit();
    component.messages = [{ role: 'user', content: 'Previous question' }, {
      role: 'assistant',
      content: 'Previous answer',
    }];
    component.hasAcknowledgedProviderData = true;
    component.draft = 'Try again';

    component.send();

    expect(component.draft).toBe('Try again');
    expect(component.messages).toHaveLength(2);
    expect(component.error).toBe('The AI provider is currently unavailable.');
  });

  it('shows validation errors instead of silently clearing them', () => {
    assistant.send.mockReturnValue(throwError(() => new HttpErrorResponse({
      status: 400,
      error: { errors: { messages: ['Acknowledge the data-sharing notice.'] } },
    })));
    component.ngOnInit();
    component.hasAcknowledgedProviderData = true;
    component.draft = 'Explain the report.';

    component.send();

    expect(component.error).toBe('Acknowledge the data-sharing notice.');
    expect(component.draft).toBe('Explain the report.');
  });

  it('does not send questions when AI assistance is not configured', () => {
    assistant.getStatus.mockReturnValue(of({ isAvailable: false }));
    component.ngOnInit();
    component.draft = 'Explain the report.';

    component.send();

    expect(assistant.send).not.toHaveBeenCalled();
  });

  it('requires acknowledgement before sending company data to OpenAI', () => {
    component.ngOnInit();
    component.draft = 'Explain the report.';

    component.send();

    expect(assistant.send).not.toHaveBeenCalled();
  });

  it('cancels a pending request and restores its draft', () => {
    assistant.send.mockReturnValue(new Subject());
    component.ngOnInit();
    component.hasAcknowledgedProviderData = true;
    component.draft = 'Explain the report.';

    component.send();
    component.cancelRequest();

    expect(component.isSending).toBe(false);
    expect(component.messages).toEqual([]);
    expect(component.draft).toBe('Explain the report.');
  });

  it('minimizes and restores the chat without clearing its conversation', () => {
    component.messages = [
      { role: 'user', content: 'Previous question' },
      { role: 'assistant', content: 'Previous answer' },
    ];
    component.isOpen = true;

    component.minimize();

    expect(component.isOpen).toBe(false);
    expect(component.isMinimized).toBe(true);

    component.restore();

    expect(component.isOpen).toBe(true);
    expect(component.isMinimized).toBe(false);
    expect(component.messages).toHaveLength(2);
  });
});
