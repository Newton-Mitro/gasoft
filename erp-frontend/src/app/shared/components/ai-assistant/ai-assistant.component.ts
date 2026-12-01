import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectorRef, Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subscription, TimeoutError, timeout } from 'rxjs';
import { errorMessage } from '../../utils/page-utils';
import {
  AiAssistantMessage,
  AiAssistantService,
  AiAssistantSource,
} from '../../services/ai-assistant.service';

interface ChatMessage extends AiAssistantMessage {
  sources?: AiAssistantSource[];
}

@Component({
  selector: 'app-ai-assistant',
  imports: [FormsModule, RouterLink],
  templateUrl: './ai-assistant.component.html',
  styleUrl: './ai-assistant.component.css',
})
export class AiAssistantComponent implements OnInit {
  isOpen = false;
  isMinimized = false;
  isLoadingStatus = true;
  isAvailable: boolean | null = null;
  isSending = false;
  hasAcknowledgedProviderData = false;
  draft = '';
  error = '';
  messages: ChatMessage[] = [];
  private requestSubscription: Subscription | null = null;
  private requestVersion = 0;
  private pendingQuestion = '';
  private priorMessages: ChatMessage[] = [];

  constructor(
    private readonly assistant: AiAssistantService,
    private readonly changeDetector: ChangeDetectorRef,
  ) {}

  get canSend(): boolean {
    const content = this.draft.trim();
    return !!content && content.length <= 2000 && !this.isSending &&
      (getLocalReply(content) !== null || (this.isAvailable === true && this.hasAcknowledgedProviderData));
  }

  ngOnInit(): void {
    this.checkAvailability();
  }

  checkAvailability(): void {
    this.isLoadingStatus = true;
    this.error = '';
    this.assistant.getStatus().subscribe({
      next: (status) => {
        this.isAvailable = status.isAvailable;
        this.isLoadingStatus = false;
        this.changeDetector.markForCheck();
      },
      error: (error) => {
        this.isAvailable = null;
        this.isLoadingStatus = false;
        this.error = this.getErrorMessage(error, 'Could not check AI assistant availability.');
        this.changeDetector.markForCheck();
      },
    });
  }

  toggle(): void {
    if (this.isMinimized) {
      this.restore();
      return;
    }
    this.isOpen = !this.isOpen;
    this.error = '';
  }

  minimize(): void {
    this.isOpen = false;
    this.isMinimized = true;
  }

  restore(): void {
    this.isMinimized = false;
    this.isOpen = true;
  }

  close(): void {
    this.isMinimized = false;
    this.isOpen = false;
  }

  clear(): void {
    this.messages = [];
    this.error = '';
  }

  send(): void {
    const content = this.draft.trim();
    if (!content || content.length > 2000 || this.isSending) return;

    const localReply = getLocalReply(content);
    if (localReply !== null) {
      this.messages = [...this.messages,
        { role: 'user', content },
        { role: 'assistant', content: localReply },
      ];
      this.draft = '';
      this.error = '';
      return;
    }

    if (!this.isAvailable || !this.hasAcknowledgedProviderData) return;

    const priorMessages = this.messages;
    this.priorMessages = priorMessages;
    this.pendingQuestion = content;
    const userMessage: ChatMessage = { role: 'user', content };
    const history = [...priorMessages.slice(-10), userMessage].map(({ role, content: text }) => ({
      role,
      content: text,
    }));
    this.messages = [...priorMessages, userMessage];
    this.draft = '';
    this.error = '';
    this.isSending = true;
    const requestVersion = ++this.requestVersion;

    const subscription = this.assistant.send(history, this.hasAcknowledgedProviderData)
      .pipe(timeout({ first: 30_000 }))
      .subscribe({
      next: (reply) => {
        if (requestVersion !== this.requestVersion) return;
        this.messages = [...this.messages, {
          role: 'assistant',
          content: reply.content,
          sources: reply.sources,
        }];
        this.isSending = false;
        this.requestSubscription = null;
        this.pendingQuestion = '';
        this.changeDetector.markForCheck();
      },
      error: (error) => {
        if (requestVersion !== this.requestVersion) return;
        this.messages = priorMessages;
        this.draft = content;
        this.error = error instanceof TimeoutError
          ? 'The assistant took too long to respond. Please try again.'
          : this.getErrorMessage(error, 'The assistant could not complete that request.');
        this.isSending = false;
        this.requestSubscription = null;
        this.pendingQuestion = '';
        this.changeDetector.markForCheck();
      },
      });
    this.requestSubscription = subscription.closed ? null : subscription;
  }

  cancelRequest(): void {
    if (!this.isSending) return;
    this.requestVersion++;
    this.requestSubscription?.unsubscribe();
    this.requestSubscription = null;
    this.messages = this.priorMessages;
    this.draft = this.pendingQuestion;
    this.pendingQuestion = '';
    this.isSending = false;
  }

  private getErrorMessage(error: unknown, fallback: string): string {
    if (error instanceof HttpErrorResponse) {
      const body = error.error;
      if (isRecord(body) && isRecord(body['errors'])) {
        const validationErrors = body['errors'];
        for (const value of Object.values(validationErrors)) {
          if (!Array.isArray(value)) continue;
          const message = value.find((item): item is string =>
            typeof item === 'string' && item.trim().length > 0);
          if (message) return message;
        }
      }
    }

    return errorMessage(error, fallback) || fallback;
  }
}

function getLocalReply(content: string): string | null {
  const message = content.trim().replace(/[.!?,]+$/, '').trim().toLowerCase();
  switch (message) {
    case 'hi':
    case 'hello':
    case 'hey':
    case 'hi there':
    case 'hello there':
    case 'hey there':
      return "Hi! I'm Finora Assistant. I can help explain your financial reports. For example, ask me to summarize your income statement for a date range.";
    case 'good morning':
      return "Good morning! I'm Finora Assistant. I can help explain your financial reports. For example, ask me to summarize your income statement for a date range.";
    case 'good afternoon':
      return "Good afternoon! I'm Finora Assistant. I can help explain your financial reports. For example, ask me to summarize your income statement for a date range.";
    case 'good evening':
      return "Good evening! I'm Finora Assistant. I can help explain your financial reports. For example, ask me to summarize your income statement for a date range.";
    case 'what can you do':
    case 'what can you do for me':
    case 'what can you help me with':
    case 'what are your capabilities':
    case 'list your capabilities':
    case 'list what you can do':
    case 'give me a list of what you can do':
      return "I can summarize cash flow, trial balances, and income statements for a date range; explain balance sheets and receivables-aging totals as of a date; and link you to source reports. I can't access customer-level receivables documents or change records.";
    case 'thanks':
    case 'thank you':
      return "You're welcome! Ask me about a financial report whenever you're ready.";
    default:
      return null;
  }
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === 'object' && !Array.isArray(value);
}
