import { HttpErrorResponse } from '@angular/common/http';
import { of, Subject, throwError } from 'rxjs';
import { AiAssistantComponent } from './ai-assistant.component';

describe('AiAssistantComponent', () => {
  let assistant: {
    getStatus: ReturnType<typeof vi.fn>;
    send: ReturnType<typeof vi.fn>;
  };
  let changeDetector: { markForCheck: ReturnType<typeof vi.fn> };
  let component: AiAssistantComponent;

  beforeEach(() => {
    assistant = {
      getStatus: vi.fn(() => of({ isAvailable: true })),
      send: vi.fn(() => of({ content: 'Cash increased.', sources: [] })),
    };
    changeDetector = { markForCheck: vi.fn() };
    component = new AiAssistantComponent(assistant as never, changeDetector as never);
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

  it('marks the view for checking when an asynchronous reply arrives', () => {
    const pendingResponse = new Subject<{ content: string; sources: never[] }>();
    assistant.send.mockReturnValue(pendingResponse);
    component.ngOnInit();
    changeDetector.markForCheck.mockClear();
    component.hasAcknowledgedProviderData = true;
    component.draft = 'How did cash change?';

    component.send();
    pendingResponse.next({ content: 'Cash increased.', sources: [] });

    expect(changeDetector.markForCheck).toHaveBeenCalled();
    expect(component.isSending).toBe(false);
    expect(component.messages.at(-1)?.content).toBe('Cash increased.');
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

  it('answers greetings locally without provider configuration or acknowledgement', () => {
    assistant.getStatus.mockReturnValue(of({ isAvailable: false }));
    component.ngOnInit();
    component.draft = 'Hi';

    expect(component.canSend).toBe(true);
    component.send();

    expect(assistant.send).not.toHaveBeenCalled();
    expect(component.messages).toEqual([
      { role: 'user', content: 'Hi' },
      {
        role: 'assistant',
        content: expect.stringContaining('Consolidated trial balance:'),
      },
    ]);
    const reply = component.messages[1].content;
    for (const report of [
      'Trial balance',
      'Retained earnings',
      'Income statement',
      'Balance sheet',
      'Budget vs. actual',
      'Cash flow',
      'Inventory valuation',
      'Inventory movements',
      'Tax summary',
      'Sales analysis',
      'Purchasing analysis',
      'Customer statement',
      'Receivables aging',
      'Payables aging',
      'Installment aging',
      'Fixed-asset depreciation',
      'Consolidated trial balance',
    ]) {
      expect(reply).toContain(`${report}:`);
    }
    expect(reply).toContain('"Summarize my trial balance from 2026-01-01 to 2026-01-31."');
    expect(reply).toContain('Aging reports provide totals only.');
  });

  it('answers good evening locally without starting a provider request', () => {
    assistant.getStatus.mockReturnValue(of({ isAvailable: false }));
    component.ngOnInit();
    component.draft = 'Good evening!';

    expect(component.canSend).toBe(true);
    component.send();

    expect(assistant.send).not.toHaveBeenCalled();
    expect(component.isSending).toBe(false);
    expect(component.messages[1].content).toContain('Good evening!');
  });

  it('shows a timeout message and restores the question when the provider stalls', () => {
    const pendingResponse = new Subject<{ content: string; sources: never[] }>();
    assistant.send.mockReturnValue(pendingResponse);
    component.ngOnInit();
    component.hasAcknowledgedProviderData = true;
    component.draft = 'Summarize my income statement.';

    vi.useFakeTimers();
    try {
      component.send();
      vi.advanceTimersByTime(30_000);

      expect(component.isSending).toBe(false);
      expect(component.error).toBe('The assistant took too long to respond. Please try again.');
      expect(component.draft).toBe('Summarize my income statement.');
    } finally {
      vi.useRealTimers();
    }
  });

  it('requires acknowledgement before sending company data to Ollama', () => {
    component.ngOnInit();
    component.draft = 'Explain the report.';

    component.send();

    expect(assistant.send).not.toHaveBeenCalled();
  });

  it('cancels a pending request and restores its draft', () => {
    let deliverLateResponse: ((response: { content: string; sources: never[] }) => void) | undefined;
    assistant.send.mockReturnValue({
      pipe: () => ({
        subscribe: (observer: { next: typeof deliverLateResponse }) => {
          deliverLateResponse = observer.next;
          return { closed: false, unsubscribe: vi.fn() };
        },
      }),
    } as never);
    component.ngOnInit();
    component.hasAcknowledgedProviderData = true;
    component.draft = 'Explain the report.';

    component.send();
    component.cancelRequest();
    deliverLateResponse?.({ content: 'Late response', sources: [] });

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
