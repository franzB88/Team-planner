# Coding and documentation conventions

## Language

- All code, identifiers, comments, log messages, commit messages, pull requests and
  technical documentation are in **English**.
- User-facing text is never hard-coded. It lives in translation files.
  UI languages: English, Portuguese (Brazil) and Spanish (decided 2026-11-10 for OpTasks, kept).
  Emails are always English. Every text exists in all three languages (`web/src/i18n/`).
- In the texts of the web client `{app}` stands for OpTasks and `{code}` for the short code of
  its company; `web/src/i18n/index.ts` fills them in.

## Comments and documentation

- Every public class, method, API endpoint and React component has a short doc comment
  explaining **what it does and why**, not how.
- Non-obvious decisions are recorded in `docs/decisions/NNNN-title.md`
  (short ADRs: context, decision, consequences).
- The REST API is described with OpenAPI; API docs are generated from it.

## Code style

- Whitespace, indentation and line endings come from `.editorconfig` and `.gitattributes` (LF).
- Backend: C# with nullable reference types enabled, warnings are errors, `dotnet format` clean
  (checked in CI). The SDK version is pinned in `server/global.json`.
- Frontend: TypeScript `strict`, `tsc --noEmit` clean (checked in CI by `npm run build`).
  ESLint and Prettier follow as soon as typescript-eslint supports TypeScript 7 (today it stops
  at 6.0); until then keep the style of the surrounding code.
- Small, focused functions. Names describe domain concepts
  (`PunchPoint`, `DrawingRevision`, `OrgChartRole`), not technical ones.

## UI design

Design C, chosen by Franz on 2026-11-10 (tokens and styles in `web/src/styles.css`):

- Dürr-blue side navigation; on phones a bottom bar instead.
- White header and white background; content in white cards **without borders**, with a light
  shadow; corner radius **6px**.
- Colours and typeface are taken from durr.com (Franz, 2026-11-11): `--accent: #00468e` (Dürr
  blue of the logo and headings; navigation, buttons), `--brand-light: #008dca` (links, focus,
  highlights), `--fg: #375169` (text), `--surface-2: #f6f7fb`, `--radius: 6px`. White on the
  light blue is too weak for text, so buttons and navigation use the dark Dürr blue.
- Typeface: Barlow, the durr.com typeface (SIL Open Font License), bundled with
  `@fontsource/barlow` so it also works offline and in the app; no font is loaded from Google.
- Header: the official Dürr logo (vector, from durr.com, inlined in `web/src/pages/shared/DurrLogo.tsx`)
  left, then "Team Planner"; the sign-in page shows it above "Team Planner".
- Use the tokens, never hard-coded colors, so the official values can be swapped in one place.

## Tests

- Workflow and permission rules are covered by automated tests, because errors there
  are the most expensive.
- Every bug fix comes with a test that reproduces the bug.

## Git workflow

- `main` is always deployable.
- Work happens on short-lived branches and is merged through pull requests.
- CI must be green before merging. Pull requests use the template in `.github/`; Dependabot
  opens weekly update pull requests for NuGet, npm and GitHub Actions.
- Commit messages: imperative mood, e.g. `Add tile generation for PDF pages`.

## Security

- No secrets in the repository. Use Key Vault and managed identities.
- No passwords: people sign in with Microsoft Entra ID (OpenID Connect, authorization code with
  PKCE, one configured directory only). The email of the sign-in must belong to an active OpTasks
  account; the session cookie (HttpOnly, Secure, SameSite=Lax, 10 hours without use) is checked
  against that account every 5 minutes, so a removed or deactivated OpTasks account ends it.
- State-changing API calls need the `X-TP-Client` header (CSRF protection for the cookie).
- Every response carries security headers: HSTS for one year, a Content-Security-Policy that allows
  scripts only from the own origin and images and fetches only from the own origin and the own
  blob storage, no framing, `nosniff`, `no-referrer`.
- An audit log (`fieldplanner.AuditEvents`) records sign-ins and every change of plans, teams,
  lists, trainings and instruments.
- Every data access checks the person's role in Team Planner (permission service); tested.
- The OpTasks key API is called with the email in the request body, not in the URL.
- Personal data handling follows LGPD (Brazil); the data stays in Brazil South.
- The supply chain is checked in CI (security review 2026-11-25): the build fails on a NuGet or
  npm package (shipped dependencies, also indirect ones) with a known high or critical
  vulnerability, the .NET security analyzers run in every build of the API
  (`AnalysisModeSecurity`), and GitHub Actions are pinned to a commit id with the version as a
  comment; Dependabot proposes updates of all three.

## Licenses

- Prefer MIT, BSD and Apache-2.0 dependencies.
- No AGPL/GPL components in deployed code without explicit approval.
