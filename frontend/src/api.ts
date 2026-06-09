import axios from 'axios';

const baseURL = import.meta.env.VITE_API_BASE_URL ?? '';

const client = axios.create({ baseURL });

// Attach JWT from localStorage to every request
client.interceptors.request.use((config) => {
  const token = localStorage.getItem('token');
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

// ── Types ─────────────────────────────────────────────────────────────────────
export interface AuthResponse {
  accessToken: string;
  email: string;
  displayName: string;
  expiresAt: string;
}

export interface MessageDto {
  id: string;
  role: 'user' | 'assistant';
  content: string;
  createdAt: string;
}

export interface ConversationDto {
  id: string;
  title: string;
  createdAt: string;
  updatedAt: string;
  messages: MessageDto[];
}

export interface DocumentDto {
  id: string;
  fileName: string;
  contentType: string;
  fileSizeBytes: number;
  status: string;
  chunkCount: number;
  createdAt: string;
}

// ── Auth ──────────────────────────────────────────────────────────────────────
export const auth = {
  login: (email: string, password: string) =>
    client.post<AuthResponse>('/api/auth/login', { email, password }),
  register: (email: string, password: string, displayName: string) =>
    client.post<AuthResponse>('/api/auth/register', { email, password, displayName }),
};

// ── Documents ─────────────────────────────────────────────────────────────────
export const documents = {
  list: () => client.get<DocumentDto[]>('/api/documents'),
  upload: (file: File) => {
    const form = new FormData();
    form.append('file', file);
    return client.post('/api/documents', form);
  },
};

// ── Chat (non-streaming reads) ────────────────────────────────────────────────
export const chat = {
  getConversations: () => client.get<ConversationDto[]>('/api/chat/conversations'),
  getConversation: (id: string) => client.get<ConversationDto>(`/api/chat/conversations/${id}`),
};

// ── Chat streaming (SSE over fetch, since we need a JWT header on a POST) ──────
export async function streamChat(
  question: string,
  conversationId: string | undefined,
  onToken: (token: string) => void,
  onDone: () => void,
  onError: (err: string) => void,
  signal: AbortSignal,
): Promise<void> {
  try {
    const token = localStorage.getItem('token');
    const res = await fetch(`${baseURL}/api/chat/stream`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
      },
      body: JSON.stringify({ question, conversationId: conversationId ?? null }),
      signal,
    });

    if (!res.ok || !res.body) {
      onError(`Request failed (${res.status})`);
      return;
    }

    const reader = res.body.getReader();
    const decoder = new TextDecoder();
    let buffer = '';

    for (;;) {
      const { done, value } = await reader.read();
      if (done) break;

      buffer += decoder.decode(value, { stream: true });
      const events = buffer.split('\n\n');
      buffer = events.pop() ?? '';

      for (const evt of events) {
        const trimmed = evt.trim();
        if (!trimmed.startsWith('data:')) continue;
        const payload = trimmed.slice(5).trim();
        if (payload === '[DONE]') {
          onDone();
          return;
        }
        try {
          onToken(JSON.parse(payload) as string);
        } catch {
          onToken(payload);
        }
      }
    }

    onDone();
  } catch (err) {
    if ((err as Error).name === 'AbortError') {
      onDone();
      return;
    }
    onError((err as Error).message ?? 'Stream error');
  }
}
