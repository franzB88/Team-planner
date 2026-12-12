import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { ErrorBoundary } from './pages/shared/ErrorBoundary';
// Barlow, the durr.com typeface (OFL-1.1); latin covers English, Portuguese and Spanish.
import '@fontsource/barlow/latin-400.css';
import '@fontsource/barlow/latin-500.css';
import '@fontsource/barlow/latin-600.css';
import '@fontsource/barlow/latin-700.css';
import './styles.css';

document.title = 'Team Planner';
createRoot(document.getElementById('root')!).render(
  <StrictMode>
    {/* Never a white page: whatever fails, the person sees a message and "Reload". */}
    <ErrorBoundary whole>
      <App />
    </ErrorBoundary>
  </StrictMode>,
);
