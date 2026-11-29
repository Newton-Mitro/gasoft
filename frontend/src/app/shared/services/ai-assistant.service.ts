import { Injectable } from '@angular/core';
import { defer, Observable } from 'rxjs';
import { ApiService } from '../../core/api.service';

export interface AiAssistantMessage {
  role: 'user' | 'assistant';
  content: string;
}

export interface AiAssistantSource {
  title: string;
  path: string;
  period: string;
  queryParams: Record<string, string>;
}

export interface AiAssistantReply {
  content: string;
  sources: AiAssistantSource[];
}

@Injectable({ providedIn: 'root' })
export class AiAssistantService {
  constructor(private readonly api: ApiService) {}

  getStatus(): Observable<{ isAvailable: boolean }> {
    return defer(() => this.api.get<{ isAvailable: boolean }>('ai-assistant/status'));
  }

  send(messages: AiAssistantMessage[], acknowledgeProviderData: boolean): Observable<AiAssistantReply> {
    return defer(() => this.api.post<AiAssistantReply>('ai-assistant/messages', {
      messages,
      acknowledgeProviderData,
    }));
  }
}
