import { useState, useEffect, useRef } from 'react';
import { documents, chat, streamChat } from '../api';
import type { ConversationDto, DocumentDto } from '../api';

interface Props { onLogout: () => void; }

interface Message { id: string; role: 'user' | 'assistant'; content: string; streaming?: boolean; }

export default function ChatPage({ onLogout }: Props) {
  const [conversations, setConversations] = useState<ConversationDto[]>([]);
  const [activeConvId, setActiveConvId] = useState<string | undefined>();
  const [messages, setMessages] = useState<Message[]>([]);
  const [input, setInput] = useState('');
  const [sending, setSending] = useState(false);
  const [docs, setDocs] = useState<DocumentDto[]>([]);
  const [uploading, setUploading] = useState(false);
  const [uploadError, setUploadError] = useState('');
  const [sidePanel, setSidePanel] = useState<'conversations' | 'documents'>('conversations');
  const bottomRef = useRef<HTMLDivElement>(null);
  const abortRef = useRef<AbortController | null>(null);

  useEffect(() => {
    chat.getConversations().then(r => setConversations(r.data)).catch(() => {});
    documents.list().then(r => setDocs(r.data)).catch(() => {});
  }, []);

  useEffect(() => {
    bottomRef.current?.scrollIntoView({ behavior: 'smooth' });
  }, [messages]);

  const loadConversation = async (id: string) => {
    setActiveConvId(id);
    const r = await chat.getConversation(id);
    setMessages(r.data.messages.map(m => ({ id: m.id, role: m.role, content: m.content })));
  };

  const newConversation = () => {
    setActiveConvId(undefined);
    setMessages([]);
  };

  const sendMessage = async () => {
    if (!input.trim() || sending) return;
    const question = input.trim();
    setInput('');
    setSending(true);

    const userMsg: Message = { id: crypto.randomUUID(), role: 'user', content: question };
    const assistantMsg: Message = { id: crypto.randomUUID(), role: 'assistant', content: '', streaming: true };
    setMessages(prev => [...prev, userMsg, assistantMsg]);

    abortRef.current = new AbortController();

    streamChat(
      question,
      activeConvId,
      (token) => setMessages(prev => prev.map(m =>
        m.id === assistantMsg.id ? { ...m, content: m.content + token } : m
      )),
      () => {
        setMessages(prev => prev.map(m =>
          m.id === assistantMsg.id ? { ...m, streaming: false } : m
        ));
        setSending(false);
        chat.getConversations().then(r => setConversations(r.data)).catch(() => {});
      },
      (err) => {
        setMessages(prev => prev.map(m =>
          m.id === assistantMsg.id ? { ...m, content: `Error: ${err}`, streaming: false } : m
        ));
        setSending(false);
      },
      abortRef.current.signal
    );
  };

  const handleFileUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    setUploadError('');
    setUploading(true);
    try {
      await documents.upload(file);
      const r = await documents.list();
      setDocs(r.data);
    } catch (err: any) {
      setUploadError(err.response?.data?.detail ?? 'Upload failed');
    } finally {
      setUploading(false);
      e.target.value = '';
    }
  };

  return (
    <div style={styles.layout}>
      {/* Sidebar */}
      <div style={styles.sidebar}>
        <div style={styles.sidebarHeader}>
          <button style={styles.newChat} onClick={newConversation}>+ New Chat</button>
          <button style={styles.logoutBtn} onClick={onLogout} title="Logout">⎋</button>
        </div>

        <div style={styles.tabs}>
          <button style={sidePanel === 'conversations' ? styles.tabActive : styles.tab}
            onClick={() => setSidePanel('conversations')}>Chats</button>
          <button style={sidePanel === 'documents' ? styles.tabActive : styles.tab}
            onClick={() => setSidePanel('documents')}>Docs</button>
        </div>

        {sidePanel === 'conversations' && (
          <div style={styles.list}>
            {conversations.map(c => (
              <div key={c.id} style={{ ...styles.listItem, ...(c.id === activeConvId ? styles.listItemActive : {}) }}
                onClick={() => loadConversation(c.id)}>
                {c.title}
              </div>
            ))}
          </div>
        )}

        {sidePanel === 'documents' && (
          <div style={styles.list}>
            <label style={styles.uploadLabel}>
              {uploading ? 'Uploading...' : '+ Upload PDF / TXT'}
              <input type="file" accept=".pdf,.txt" onChange={handleFileUpload} style={{ display: 'none' }} disabled={uploading} />
            </label>
            {uploadError && <p style={styles.error}>{uploadError}</p>}
            {docs.map(d => (
              <div key={d.id} style={styles.listItem}>
                <div style={styles.docName}>{d.fileName}</div>
                <div style={{ ...styles.docStatus, color: d.status === 'Indexed' ? '#4ade80' : '#fbbf24' }}>{d.status}</div>
              </div>
            ))}
          </div>
        )}
      </div>

      {/* Chat area */}
      <div style={styles.chatArea}>
        <div style={styles.messages}>
          {messages.length === 0 && (
            <div style={styles.empty}>
              <h2 style={{ color: '#94a3b8' }}>Ask anything about your documents</h2>
              <p style={{ color: '#64748b' }}>Upload a PDF or TXT file in the Docs panel, then start chatting.</p>
            </div>
          )}
          {messages.map(m => (
            <div key={m.id} style={{ ...styles.msg, ...(m.role === 'user' ? styles.userMsg : styles.assistantMsg) }}>
              <div style={styles.msgRole}>{m.role === 'user' ? 'You' : 'Assistant'}</div>
              <pre style={styles.msgContent}>{m.content}{m.streaming ? '▌' : ''}</pre>
            </div>
          ))}
          <div ref={bottomRef} />
        </div>

        <div style={styles.inputRow}>
          <textarea
            style={styles.textarea}
            value={input}
            onChange={e => setInput(e.target.value)}
            onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); sendMessage(); } }}
            placeholder="Ask a question… (Enter to send, Shift+Enter for newline)"
            rows={2}
          />
          <button style={styles.sendBtn} onClick={sendMessage} disabled={sending || !input.trim()}>
            {sending ? '⏳' : '➤'}
          </button>
        </div>
      </div>
    </div>
  );
}

const styles: Record<string, React.CSSProperties> = {
  layout: { display: 'flex', height: '100vh', background: '#0f1117', color: '#e2e8f0', fontFamily: 'system-ui, sans-serif' },
  sidebar: { width: '260px', background: '#1a1d2e', display: 'flex', flexDirection: 'column', borderRight: '1px solid #2d3748' },
  sidebarHeader: { display: 'flex', gap: '0.5rem', padding: '1rem' },
  newChat: { flex: 1, padding: '0.5rem', background: '#3b82f6', color: 'white', border: 'none', borderRadius: '6px', cursor: 'pointer' },
  logoutBtn: { padding: '0.5rem 0.75rem', background: 'transparent', color: '#94a3b8', border: '1px solid #2d3748', borderRadius: '6px', cursor: 'pointer' },
  tabs: { display: 'flex', padding: '0 1rem', gap: '0.5rem', marginBottom: '0.5rem' },
  tab: { flex: 1, padding: '0.4rem', background: 'transparent', border: '1px solid #2d3748', color: '#94a3b8', borderRadius: '4px', cursor: 'pointer', fontSize: '0.8rem' },
  tabActive: { flex: 1, padding: '0.4rem', background: '#3b82f6', border: 'none', color: 'white', borderRadius: '4px', cursor: 'pointer', fontSize: '0.8rem' },
  list: { flex: 1, overflowY: 'auto', padding: '0 0.5rem' },
  listItem: { padding: '0.6rem 0.75rem', borderRadius: '6px', cursor: 'pointer', fontSize: '0.85rem', color: '#94a3b8', marginBottom: '2px', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' },
  listItemActive: { background: '#2d3748', color: '#e2e8f0' },
  uploadLabel: { display: 'block', padding: '0.6rem 0.75rem', background: '#2d3748', borderRadius: '6px', cursor: 'pointer', fontSize: '0.85rem', color: '#93c5fd', marginBottom: '0.5rem', textAlign: 'center' },
  error: { color: '#f87171', fontSize: '0.75rem', padding: '0 0.75rem' },
  docName: { overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', fontSize: '0.8rem' },
  docStatus: { fontSize: '0.7rem', marginTop: '2px' },
  chatArea: { flex: 1, display: 'flex', flexDirection: 'column' },
  messages: { flex: 1, overflowY: 'auto', padding: '1.5rem', display: 'flex', flexDirection: 'column', gap: '1rem' },
  empty: { flex: 1, display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', textAlign: 'center', marginTop: '20vh' },
  msg: { maxWidth: '80%', padding: '0.75rem 1rem', borderRadius: '12px' },
  userMsg: { alignSelf: 'flex-end', background: '#3b82f6', color: 'white' },
  assistantMsg: { alignSelf: 'flex-start', background: '#1e293b', border: '1px solid #2d3748' },
  msgRole: { fontSize: '0.7rem', opacity: 0.7, marginBottom: '0.25rem', fontWeight: 600 },
  msgContent: { margin: 0, fontFamily: 'inherit', fontSize: '0.9rem', whiteSpace: 'pre-wrap', wordBreak: 'break-word' },
  inputRow: { display: 'flex', gap: '0.5rem', padding: '1rem', borderTop: '1px solid #2d3748' },
  textarea: { flex: 1, padding: '0.75rem', background: '#1e293b', border: '1px solid #2d3748', borderRadius: '8px', color: '#e2e8f0', fontSize: '0.9rem', resize: 'none', fontFamily: 'inherit' },
  sendBtn: { padding: '0 1.25rem', background: '#3b82f6', color: 'white', border: 'none', borderRadius: '8px', cursor: 'pointer', fontSize: '1.2rem' },
};
