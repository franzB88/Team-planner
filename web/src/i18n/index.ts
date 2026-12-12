/**
 * Current interface language. Signed-in users use the language stored on their account
 * (chosen when they set their first password, changeable under "My account"). Before sign-in
 * the browser language is used, or the last language picked on this device.
 */
import { useSyncExternalStore } from 'react';
import { en, type Texts } from './en';
import { ptBR } from './pt-BR';
import { es } from './es';
import { fillTexts } from './fill';

export type Language = 'en' | 'pt-BR' | 'es';

/** Offered languages with their names in their own language. */
export const LANGUAGES: { code: Language; label: string }[] = [
  { code: 'en', label: 'English' },
  { code: 'pt-BR', label: 'Português (Brasil)' },
  { code: 'es', label: 'Español' },
];

const TEXTS: Record<Language, Texts> = { en, 'pt-BR': ptBR, es };

// `{app}` in the texts is OpTasks, whose people, projects and tasks Team Planner shows; `{code}` the short code of its company.
const filled: Partial<Record<Language, Texts>> = {};
function texts(language: Language): Texts {
  return filled[language] ??= fillTexts(TEXTS[language], { app: 'OpTasks', code: 'DSBR' });
}

const STORAGE_KEY = 'tp.language';
const listeners = new Set<() => void>();

/** Maps a browser language tag (e.g. "pt", "es-AR", "en-GB") to an offered language. */
export function matchLanguage(tag: string | null | undefined): Language | null {
  if (!tag) return null;
  const lower = tag.toLowerCase();
  if (lower.startsWith('pt')) return 'pt-BR';
  if (lower.startsWith('es')) return 'es';
  if (lower.startsWith('en')) return 'en';
  return null;
}

function initialLanguage(): Language {
  try {
    const stored = matchLanguage(localStorage.getItem(STORAGE_KEY));
    if (stored) return stored;
  } catch {
    // storage blocked: fall through to the browser language
  }
  const fromBrowser = typeof navigator === 'undefined' ? [] : navigator.languages ?? [navigator.language];
  for (const tag of fromBrowser) {
    const match = matchLanguage(tag);
    if (match) return match;
  }
  return 'en';
}

let current: Language = typeof window === 'undefined' ? 'en' : initialLanguage();

/** Switches the interface language and remembers it on this device. */
export function setLanguage(language: Language) {
  current = language;
  try {
    localStorage.setItem(STORAGE_KEY, language);
  } catch {
    // ignore
  }
  if (typeof document !== 'undefined') document.documentElement.lang = language;
  listeners.forEach((l) => l());
}

export function getLanguage(): Language {
  return current;
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

const currentTexts = () => texts(current);

/** Current language code; re-renders on change. */
export function useLanguage(): Language {
  return useSyncExternalStore(subscribe, getLanguage, getLanguage);
}

/** Texts of the current language; re-renders on change. */
export function useT(): Texts {
  return useSyncExternalStore(subscribe, currentTexts, currentTexts);
}

/** Texts for a language (tests, non-React code). */
export function textsFor(language: Language): Texts {
  return texts(language);
}

/** Text for an API error code; falls back to a generic message. */
export function errorText(t: Texts, code: string): string {
  return (t.errors as Record<string, string>)[code] ?? t.errors.unknown;
}
