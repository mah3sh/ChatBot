import { useState } from 'react';
import { auth } from '../api';

interface Props { onLogin: (token: string) => void; }

export default function LoginPage({ onLogin }: Props) {
  const [mode, setMode] = useState<'login' | 'register'>('login');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError('');
    setLoading(true);
    try {
      const res = mode === 'login'
        ? await auth.login(email, password)
        : await auth.register(email, password, displayName);
      onLogin(res.data.accessToken);
    } catch (err: any) {
      setError(err.response?.data?.detail ?? err.message ?? 'Authentication failed');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div style={styles.container}>
      <div style={styles.card}>
        <h1 style={styles.title}>RAG Chatbot</h1>
        <p style={styles.subtitle}>Ask questions from your documents</p>

        <div style={styles.tabs}>
          <button style={mode === 'login' ? styles.tabActive : styles.tab} onClick={() => setMode('login')}>Login</button>
          <button style={mode === 'register' ? styles.tabActive : styles.tab} onClick={() => setMode('register')}>Register</button>
        </div>

        <form onSubmit={submit} style={styles.form}>
          {mode === 'register' && (
            <input style={styles.input} placeholder="Display Name" value={displayName}
              onChange={e => setDisplayName(e.target.value)} required />
          )}
          <input style={styles.input} type="email" placeholder="Email" value={email}
            onChange={e => setEmail(e.target.value)} required />
          <input style={styles.input} type="password" placeholder="Password" value={password}
            onChange={e => setPassword(e.target.value)} required />
          {error && <p style={styles.error}>{error}</p>}
          <button style={styles.button} type="submit" disabled={loading}>
            {loading ? 'Loading...' : mode === 'login' ? 'Sign In' : 'Create Account'}
          </button>
        </form>
      </div>
    </div>
  );
}

const styles: Record<string, React.CSSProperties> = {
  container: { minHeight: '100vh', display: 'flex', alignItems: 'center', justifyContent: 'center', background: '#0f1117' },
  card: { background: '#1a1d2e', padding: '2rem', borderRadius: '12px', width: '360px', boxShadow: '0 4px 24px rgba(0,0,0,0.4)' },
  title: { color: '#e2e8f0', margin: '0 0 0.25rem', fontSize: '1.5rem' },
  subtitle: { color: '#94a3b8', margin: '0 0 1.5rem', fontSize: '0.875rem' },
  tabs: { display: 'flex', marginBottom: '1.5rem', gap: '0.5rem' },
  tab: { flex: 1, padding: '0.5rem', background: 'transparent', border: '1px solid #2d3748', color: '#94a3b8', borderRadius: '6px', cursor: 'pointer' },
  tabActive: { flex: 1, padding: '0.5rem', background: '#3b82f6', border: 'none', color: 'white', borderRadius: '6px', cursor: 'pointer' },
  form: { display: 'flex', flexDirection: 'column', gap: '0.75rem' },
  input: { padding: '0.75rem', background: '#0f1117', border: '1px solid #2d3748', borderRadius: '6px', color: '#e2e8f0', fontSize: '0.9rem' },
  button: { padding: '0.75rem', background: '#3b82f6', color: 'white', border: 'none', borderRadius: '6px', cursor: 'pointer', fontSize: '1rem', fontWeight: 600 },
  error: { color: '#f87171', fontSize: '0.85rem', margin: 0 },
};
