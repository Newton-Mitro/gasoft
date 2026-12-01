import { HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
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
  private pendingQuestion = '';
  private priorMessages: ChatMessage[] = [];

  constructor(private readonly assistant: AiAssistantService) {}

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
      },
      error: (error) => {
        this.isAvailable = null;
        this.isLoadingStatus = false;
        this.error = this.getErrorMessage(error, 'Could not check AI assistant availability.');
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
    if (!content || content.length > 2000 || this.isSending || !this.isAvailable || !this.hasAcknowledgedProviderData) return;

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

    const subscription = this.assistant.send(history, this.hasAcknowledgedProviderData).subscribe({
      next: (reply) => {
        this.messages = [...this.messages, {
          role: 'assistant',
          content: reply.content,
          sources: reply.sources,
        }];
        this.isSending = false;
        this.requestSubscription = null;
        this.pendingQuestion = '';
      },
      error: (error) => {
        this.messages = priorMessages;
        this.draft = content;
        this.error = this.getErrorMessage(error, 'The assistant could not complete that request.');
        this.isSending = false;
        this.requestSubscription = null;
        this.pendingQuestion = '';
      },
    });
    this.requestSubscription = subscription.closed ? null : subscription;
  }

  cancelRequest(): void {
    if (!this.isSending) return;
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

function isRecord(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === 'object' && !Array.isArray(value);
}
