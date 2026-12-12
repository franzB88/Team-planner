/**
 * Catches an error while a page is drawn, so that the app never turns into a white page: the
 * person sees a short message with "Reload" instead, and the menu stays usable when only the page
 * failed. The error still goes to the browser console for whoever looks into it.
 */
import { Component, type ErrorInfo, type ReactNode } from 'react';
import { useT } from '../../i18n';
import { navigate } from '../../lib/router';

function Crashed({ whole }: { whole: boolean }) {
  const t = useT();
  return (
    <div className={whole ? 'auth-page' : 'page stack'} role="alert">
      <p className="alert alert-bad">{t.common.crashed}</p>
      <div className="row">
        <button type="button" className="btn btn-primary" onClick={() => location.reload()}>{t.common.reload}</button>
        {!whole && <button type="button" className="btn btn-ghost" onClick={() => navigate('/')}>{t.common.home}</button>}
      </div>
    </div>
  );
}

/**
 * `whole` is the boundary around the whole app; without it the boundary stands around one page,
 * and a `key` that changes with the address gives the next page a fresh try.
 */
export class ErrorBoundary extends Component<{ children: ReactNode; whole?: boolean }, { failed: boolean }> {
  state = { failed: false };

  static getDerivedStateFromError() {
    return { failed: true };
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error('Page failed', error, info.componentStack);
  }

  render() {
    return this.state.failed ? <Crashed whole={!!this.props.whole} /> : this.props.children;
  }
}
