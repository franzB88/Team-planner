/**
 * The texts name the app and the own company through the placeholders `{app}` and `{code}`
 * (lib/installation.ts): every Dürr company runs its own installation with its own name. This
 * fills them in everywhere, also in what the text functions return.
 */
export function fillTexts<T>(texts: T, values: Readonly<Record<string, string>>): T {
  const pattern = new RegExp(`\\{(${Object.keys(values).join('|')})\\}`, 'g');
  const fill = (text: string) => text.replace(pattern, (_, key: string) => values[key]!);
  const walk = (value: unknown): unknown => {
    if (typeof value === 'string') return fill(value);
    if (typeof value === 'function') return (...args: unknown[]) => walk((value as (...a: unknown[]) => unknown)(...args));
    if (Array.isArray(value)) return value.map(walk);
    if (value && typeof value === 'object') return Object.fromEntries(Object.entries(value).map(([key, entry]) => [key, walk(entry)]));
    return value;
  };
  return walk(texts) as T;
}
