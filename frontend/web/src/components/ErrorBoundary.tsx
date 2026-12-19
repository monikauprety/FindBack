import { Component, type ErrorInfo, type ReactNode } from 'react';

const RELOAD_KEY = 'findback.chunk-reload';

/** After a new release the old page asks for script files that no longer exist; one reload fetches the new ones. */
function isStaleChunk(error: unknown): boolean {
  const text = error instanceof Error ? `${error.name} ${error.message}` : String(error);
  return /dynamically imported module|Importing a module script failed|ChunkLoadError|Loading chunk/i.test(text);
}

/**
 * Last line of defence for the whole app: instead of a blank white page, say what happened and offer a way on.
 * A failed script download after a release reloads the page once by itself.
 */
export class ErrorBoundary extends Component<{ children: ReactNode }, { error: unknown }> {
  state = { error: null as unknown };

  static getDerivedStateFromError(error: unknown) {
    return { error };
  }

  componentDidCatch(error: unknown, info: ErrorInfo) {
    if (isStaleChunk(error)) {
      let reloaded = false;
      try {
        reloaded = sessionStorage.getItem(RELOAD_KEY) === '1';
        sessionStorage.setItem(RELOAD_KEY, '1');
      } catch {
        /* storage blocked: reload anyway, once per page view */
      }
      if (!reloaded) {
        window.location.reload();
        return;
      }
    }
    console.error('FindBack stopped on an unexpected error', error, info.componentStack);
  }

  componentDidMount() {
    try {
      sessionStorage.removeItem(RELOAD_KEY);
    } catch {
      /* ignore */
    }
  }

  render() {
    if (!this.state.error) return this.props.children;
    const stale = isStaleChunk(this.state.error);
    return (
      <div className="page" role="alert" style={{ maxWidth: 560, margin: '64px auto', padding: '0 16px' }}>
        <h1>{stale ? 'FindBack was updated' : 'Something went wrong on this page'}</h1>
        <p>
          {stale
            ? 'A newer version is available. Reload the page to continue; nothing you saved is lost.'
            : 'The page ran into a problem it did not expect. Reloading usually fixes it. Your reports and claims are safe.'}
        </p>
        <p style={{ display: 'flex', gap: 12, flexWrap: 'wrap' }}>
          <button type="button" className="btn" onClick={() => window.location.reload()}>Reload the page</button>
          <a className="btn btn-outline" href="/">Go to the start page</a>
        </p>
      </div>
    );
  }
}
