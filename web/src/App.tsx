/**
 * App shell of Team Planner in the design of OpTasks (Dürr-blue side navigation on wide screens,
 * a bottom bar on phones, white header). The person signs in with Microsoft Entra ID and is the
 * OpTasks account with the same email (docs/decisions/0001-separate-app.md).
 */
import { Fragment, useEffect, useState, type FormEvent } from 'react';
import {
  api, ApiError, FIELD_PLANNER_PATH, FIELD_PLANNER_PROJECTS_PATH, FIELD_PLANNER_SETUP_PATH, FIELD_PLANNER_SCHEDULE_PATH, FIELD_PLANNER_TASKS_PATH,
  FIELD_PLANNER_TEAM_PATH, FIELD_PLANNER_TRAININGS_PATH, FIELD_PLANNER_INSTRUMENTS_PATH, FIELD_PLANNER_UTILISATION_PATH, fieldPlanner, NO_PLANNER,
  PLANNER_ADMIN_PARTS, plannerAdminAreaPath, plannerAdminAreas, plannerAdminPartPath, plannerAdminPlace, signInUrl, whenSignedOut,
  type Me, type PlannerAccess, type SignInOptions,
} from './lib/api';
import { navigate, usePath } from './lib/router';
import { errorText, useT } from './i18n';
import { DurrLogo } from './pages/shared/DurrLogo';
import { ErrorBoundary } from './pages/shared/ErrorBoundary';
import { FieldPlannerProjects } from './pages/fieldplanner/FieldPlannerPages';
import { FieldPlannerSetup } from './pages/fieldplanner/SetupPage';
import { FieldPlannerStart } from './pages/fieldplanner/StartPage';
import { FieldPlannerTeamRoute } from './pages/fieldplanner/TeamPage';
import { FieldPlannerMemberPage, FieldPlannerProjectPage } from './pages/fieldplanner/DetailPages';
import { FieldPlannerScheduleRoute } from './pages/fieldplanner/SchedulePage';
import { FieldPlannerUtilisation } from './pages/fieldplanner/UtilisationPage';
import { FieldPlannerTasks } from './pages/fieldplanner/TasksPage';
import { FieldPlannerTrainings } from './pages/fieldplanner/TrainingsPage';
import { FieldPlannerInstruments } from './pages/fieldplanner/InstrumentsPage';

/** Pages that work without a session. */
const SIGN_IN_PATH = '/sign-in';
const REFUSED_PATH = '/signin-refused';

const ICONS: Record<string, string> = {
  admin: 'M12 2l8 3v6c0 5-3.4 9.3-8 11-4.6-1.7-8-6-8-11V5zm0 4.5a3 3 0 1 0 0 6 3 3 0 0 0 0-6z',
  get plannerAdmin() { return this.admin; },
  projects: 'M9 2h6v5H9zM2 17h6v5H2zm14 0h6v5h-6zM11 7h2v4h7v6h-2v-4H6v4H4v-6h7z',
  users: 'M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zm-7 9a7 7 0 0 1 14 0zm15-9a3 3 0 1 0 0-6v6zm1 9h4a6 6 0 0 0-6-6 8 8 0 0 1 2 6z',
  planner: 'M7 2h2v2h6V2h2v2h4v18H3V4h4zm12 8H5v10h14zM7 12h6v2H7zm4 4h6v2h-6z',
  schedule: 'M3 4h18v2H3zm2 5h9v3H5zm5 5h9v3h-9zm-5 5h6v2H5z',
  plannerTasks: 'M4 5h2v2H4zm4 0h12v2H8zM4 11h2v2H4zm4 0h12v2H8zm-4 6h2v2H4zm4 0h12v2H8z',
  utilisation: 'M4 20V10h3v10zm6.5 0V4h3v16zM17 20v-7h3v7z',
  trainings: 'M4 3h16v13H4zm2 2v9h12V5zm2 2h8v2H8zm0 3h5v2H8zm1 7h2v5l-1-1-1 1zm4 0h2v5l-1-1-1 1z',
  more: 'M4 10.5a1.5 1.5 0 1 1 0 3 1.5 1.5 0 0 1 0-3zm8 0a1.5 1.5 0 1 1 0 3 1.5 1.5 0 0 1 0-3zm8 0a1.5 1.5 0 1 1 0 3 1.5 1.5 0 0 1 0-3z',
  // A gauge: the measuring instruments.
  instruments: 'M12 4a9 9 0 0 0-9 9c0 2 .7 3.9 1.8 5.4L6.4 17A7 7 0 1 1 19 13a7 7 0 0 1-1.4 4l1.6 1.4A9 9 0 0 0 12 4zm4.2 4.4-5 4.1a1.6 1.6 0 1 0 2.3 2.3z',
};

function Icon({ name }: { name: string }) {
  return (
    <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden className="nav-icon">
      <path d={ICONS[name]} fill="currentColor" />
    </svg>
  );
}

function initials(name: string): string {
  return name.split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]!.toUpperCase()).join('');
}

/** Signed-in area with navigation. */
function Shell({ me, path }: { me: Me; path: string }) {
  const t = useT();
  const [planner, setPlanner] = useState<PlannerAccess | undefined>(undefined);
  const loadPlanner = () => { fieldPlanner.access().then(setPlanner, () => setPlanner(NO_PLANNER)); };
  useEffect(loadPlanner, [me.id]);

  // The whole app is Team Planner: "/" is its start page.
  useEffect(() => { if (path === '/' && location.pathname === '/') navigate(FIELD_PLANNER_PATH, true); }, [path]);

  const nav = [
    { key: 'planner', to: FIELD_PLANNER_PATH, label: t.fieldPlanner.start },
    ...(planner?.projects ? [{ key: 'projects', to: FIELD_PLANNER_PROJECTS_PATH, label: t.fieldPlanner.projects.title }] : []),
    { key: 'plannerTasks', to: FIELD_PLANNER_TASKS_PATH, label: t.fieldPlanner.tasks.pageTitle },
    { key: 'schedule', to: FIELD_PLANNER_SCHEDULE_PATH, label: t.fieldPlanner.plan.title },
    ...(planner && (planner.leadOf.length > 0 || planner.activate) ? [{ key: 'users', to: FIELD_PLANNER_TEAM_PATH, label: t.fieldPlanner.team.title }] : []),
    ...(planner?.utilisation ? [{ key: 'utilisation', to: FIELD_PLANNER_UTILISATION_PATH, label: t.fieldPlanner.utilisation.title }] : []),
    { key: 'trainings', to: FIELD_PLANNER_TRAININGS_PATH, label: t.fieldPlanner.trainings.title },
    { key: 'instruments', to: FIELD_PLANNER_INSTRUMENTS_PATH, label: t.fieldPlanner.instruments.title },
    ...(planner && (planner.leadOf.length > 0 || planner.activate || planner.adminOf.length > 0) ? [{ key: 'plannerAdmin', to: FIELD_PLANNER_SETUP_PATH, label: t.fieldPlanner.setup.title }] : []),
  ];
  // On a phone the menu keeps its first five entries and "More"; the rest opens above the bar.
  const navExtra = planner?.open && nav.length > 6 ? nav.slice(5) : [];
  const [moreOpen, setMoreOpen] = useState(false);
  useEffect(() => { setMoreOpen(false); }, [path]);

  async function signOut() {
    try {
      await api.signOut();
    } finally {
      location.assign(SIGN_IN_PATH);
    }
  }

  // "Admin" has two areas (department, master admin) and the lists of an area below it while it is open.
  const plannerAreas = planner ? plannerAdminAreas(planner) : [];
  const plannerPlace = plannerAdminPlace(path);
  const plannerAdminOpen = plannerAreas.length > 0 && (path === FIELD_PLANNER_SETUP_PATH || path.startsWith(`${FIELD_PLANNER_SETUP_PATH}/`));
  const plannerAreaHere = plannerPlace && plannerAreas.includes(plannerPlace.area) ? plannerPlace.area : undefined;
  const plannerAdminFirst = !plannerAdminOpen || (plannerAreaHere && plannerPlace?.part) ? undefined
    : plannerAdminPartPath(plannerAreaHere ?? plannerAreas[0]!, PLANNER_ADMIN_PARTS[plannerAreaHere ?? plannerAreas[0]!][0]);
  useEffect(() => {
    if (plannerAdminFirst && location.pathname === path) navigate(plannerAdminFirst, true);
  }, [plannerAdminFirst, path]);
  const plannerAreaLabel = { department: t.fieldPlanner.setup.ofDepartment, master: t.fieldPlanner.setup.master };
  const plannerParts = plannerAreaHere
    ? PLANNER_ADMIN_PARTS[plannerAreaHere].map((p) => ({ to: plannerAdminPartPath(plannerAreaHere, p), label: t.fieldPlanner.setup.tabs[p], here: plannerPlace?.part === p }))
    : [];
  const isActive = (to: string) => (to === FIELD_PLANNER_PATH ? path === to : path === to || path.startsWith(`${to}/`));

  let page;
  if (planner === undefined || path === '/') {
    page = null; // until the server said what the person is in Team Planner
  } else if (!planner.open) {
    page = (
      <div className="page stack">
        <h1>{t.fieldPlanner.title}</h1>
        <p className="muted">{t.fieldPlanner.closed}</p>
      </div>
    );
  } else if (path === FIELD_PLANNER_PATH) {
    page = <FieldPlannerStart access={planner} />;
  } else if (path === FIELD_PLANNER_PROJECTS_PATH && planner.projects) {
    page = <FieldPlannerProjects />;
  } else if (path.startsWith(`${FIELD_PLANNER_PROJECTS_PATH}/`) && planner.projects) {
    page = <FieldPlannerProjectPage key={path} access={planner} projectId={path.slice(FIELD_PLANNER_PROJECTS_PATH.length + 1)} />;
  } else if (path.startsWith(`${FIELD_PLANNER_TEAM_PATH}/`) && (planner.leadOf.length > 0 || planner.activate)) {
    page = <FieldPlannerMemberPage key={path} access={planner} memberId={path.slice(FIELD_PLANNER_TEAM_PATH.length + 1)} />;
  } else if (path === FIELD_PLANNER_SCHEDULE_PATH) {
    page = <FieldPlannerScheduleRoute access={planner} />;
  } else if (path === FIELD_PLANNER_TASKS_PATH) {
    page = <FieldPlannerTasks access={planner} />;
  } else if (path === FIELD_PLANNER_TRAININGS_PATH) {
    page = <FieldPlannerTrainings access={planner} />;
  } else if (path === FIELD_PLANNER_INSTRUMENTS_PATH) {
    page = <FieldPlannerInstruments />;
  } else if (path === FIELD_PLANNER_UTILISATION_PATH && planner.utilisation) {
    page = <FieldPlannerUtilisation />;
  } else if (path === FIELD_PLANNER_TEAM_PATH && (planner.leadOf.length > 0 || planner.activate)) {
    page = <FieldPlannerTeamRoute access={planner} myUserId={me.id} />;
  } else if (plannerAdminOpen) {
    // Without a list in the address the page is on its way to the first one, see above.
    page = plannerAreaHere && plannerPlace?.part
      ? <FieldPlannerSetup access={planner} area={plannerAreaHere} part={plannerPlace.part} onChanged={loadPlanner} />
      : null;
  } else {
    page = <div className="page"><p>{t.common.notFound}</p></div>;
  }

  return (
    <div className="shell">
      <header className="topbar">
        <DurrLogo className="brand-logo" />
        <span className="brand-divider" aria-hidden="true" />
        <span className="brand-mark">{t.fieldPlanner.title}</span>
        <span className="topbar-spacer" />
        <span className="avatar" title={me.email}>{initials(me.displayName)}</span>
        <button className="btn btn-ghost topbar-signout" onClick={signOut} aria-label={t.nav.signOut} title={t.nav.signOut}>
          <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4" /><path d="M16 17l5-5-5-5" /><path d="M21 12H9" /></svg>
          <span>{t.nav.signOut}</span>
        </button>
      </header>
      <nav className="sidenav" aria-label="Main">
        {(planner?.open ? nav : []).map((n) => (
          <a key={n.key} href={n.to} className={`nav-item${isActive(n.to) ? ' is-active' : ''}${navExtra.includes(n) ? ' nav-extra' : ''}`}
            onClick={(e) => { e.preventDefault(); navigate(n.to); }}>
            <Icon name={n.key} />
            <span>{n.label}</span>
          </a>
        )).flatMap((link, i) => (nav[i]!.key === 'plannerAdmin' ? [link, (
          <div key="planner-admin-sub" className="subnav">
            {plannerAreas.map((area) => {
              const to = plannerAdminAreaPath(area);
              const here = plannerAreaHere === area;
              return (
                <Fragment key={area}>
                  <a href={to} className={`subnav-item${here ? ' is-active' : ''}`}
                    onClick={(e) => { e.preventDefault(); navigate(to); }}>{plannerAreaLabel[area]}</a>
                  {here && (
                    <div className="subnav subnav-inner">
                      {plannerParts.map((sp) => (
                        <a key={sp.to} href={sp.to} className={`subnav-item${sp.here ? ' is-active' : ''}`} aria-current={sp.here ? 'page' : undefined}
                          onClick={(e) => { e.preventDefault(); navigate(sp.to); }}>{sp.label}</a>
                      ))}
                    </div>
                  )}
                </Fragment>
              );
            })}
          </div>
        )] : [link]))}
        {navExtra.length > 0 && (
          <button type="button" className={`nav-item nav-more${moreOpen || navExtra.some((n) => isActive(n.to)) ? ' is-active' : ''}`}
            aria-expanded={moreOpen} onClick={() => setMoreOpen(!moreOpen)}>
            <Icon name="more" />
            <span>{t.nav.more}</span>
          </button>
        )}
        {moreOpen && (
          <div className="nav-more-sheet" role="menu">
            {navExtra.map((n) => (
              <a key={n.key} href={n.to} role="menuitem" className={`nav-more-entry${isActive(n.to) ? ' is-active' : ''}`}
                onClick={(e) => { e.preventDefault(); setMoreOpen(false); navigate(n.to); }}>
                <Icon name={n.key} />
                <span>{n.label}</span>
              </a>
            ))}
          </div>
        )}
      </nav>
      <main className="content">
        {plannerAdminOpen && plannerAreas.length > 1 && (
          // Phones have no submenu; the two areas of "Admin" are tabs above the page there.
          <nav className="tabs list-tabs admin-tabs" aria-label={t.fieldPlanner.setup.title}>
            {plannerAreas.map((area) => (
              <a key={area} href={plannerAdminAreaPath(area)} className={`tab${plannerAreaHere === area ? ' is-active' : ''}`}
                onClick={(e) => { e.preventDefault(); navigate(plannerAdminAreaPath(area)); }}>{plannerAreaLabel[area]}</a>
            ))}
          </nav>
        )}
        {plannerAdminOpen && plannerParts.length > 0 && (
          <nav className="tabs list-tabs admin-tabs" aria-label={plannerAreaHere ? plannerAreaLabel[plannerAreaHere] : undefined}>
            {plannerParts.map((sp) => (
              <a key={sp.to} href={sp.to} className={`tab${sp.here ? ' is-active' : ''}`}
                onClick={(e) => { e.preventDefault(); navigate(sp.to); }}>{sp.label}</a>
            ))}
          </nav>
        )}
        {/* A page that fails shows a message instead of taking the whole app with it; the next address tries again. */}
        <ErrorBoundary key={path}>{page}</ErrorBoundary>
      </main>
    </div>
  );
}

/** The sign-in: Microsoft (Entra ID); on a development machine also by email. */
function SignInPage({ wanted }: { wanted: string }) {
  const t = useT();
  const [options, setOptions] = useState<SignInOptions | null>(null);
  const [email, setEmail] = useState('');
  const [error, setError] = useState<string | null>(null);
  useEffect(() => { api.signInOptions().then(setOptions, () => setOptions({ entra: true, devSignIn: false })); }, []);

  async function devSignIn(e: FormEvent) {
    e.preventDefault();
    setError(null);
    try {
      await api.devSignIn(email);
      location.assign(wanted);
    } catch (err) {
      setError(err instanceof ApiError ? err.code : 'unknown');
    }
  }

  return (
    <div className="auth-page">
      <div className="auth-card card stack">
        <DurrLogo className="auth-logo" />
        <h1>{t.fieldPlanner.title}</h1>
        <p className="muted">{t.signIn.lead}</p>
        {options?.entra !== false && (
          <a className="btn btn-primary" href={signInUrl(wanted)}>{t.signIn.microsoft}</a>
        )}
        {options && !options.entra && !options.devSignIn && <p className="alert alert-bad">{t.signIn.notConfigured}</p>}
        {options?.devSignIn && (
          <form className="stack" onSubmit={devSignIn}>
            <h2>{t.signIn.devTitle}</h2>
            <p className="hint">{t.signIn.devHint}</p>
            {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
            <label className="field"><span>{t.signIn.email}</span>
              <input required type="email" value={email} onChange={(e) => setEmail(e.target.value)} /></label>
            <button className="btn">{t.signIn.submit}</button>
          </form>
        )}
      </div>
    </div>
  );
}

/** Where the server sends a sign-in it refused: no active OpTasks account with that email, or Microsoft failed. */
function RefusedPage() {
  const t = useT();
  const reason = new URLSearchParams(location.search).get('reason');
  return (
    <div className="auth-page">
      <div className="auth-card card stack">
        <DurrLogo className="auth-logo" />
        <h1>{t.signIn.refusedTitle}</h1>
        <p className="alert alert-bad">{reason === 'failed' ? t.signIn.failed : reason === 'not_configured' ? t.signIn.notConfigured : t.signIn.refused}</p>
        <a className="btn" href={SIGN_IN_PATH}>{t.signIn.again}</a>
      </div>
    </div>
  );
}

/** Root component. */
export function App() {
  const t = useT();
  const path = usePath();
  const [me, setMe] = useState<Me | null | undefined>(undefined);
  const [fatal, setFatal] = useState<string | null>(null);

  useEffect(() => {
    api.me().then(setMe, (e) => {
      if (e instanceof ApiError && e.status === 401) setMe(null);
      else setFatal(e instanceof ApiError ? e.code : 'unknown');
    });
    // A session that ends while the app is open (signed out elsewhere, account deactivated in OpTasks).
    whenSignedOut(() => setMe(null));
    return () => whenSignedOut(null);
  }, []);

  if (path === REFUSED_PATH) return <RefusedPage />;
  if (fatal) return <div className="auth-page"><p className="alert alert-bad">{errorText(t, fatal)}</p></div>;
  if (me === undefined) return <div className="auth-page"><p>{t.common.loading}</p></div>;
  if (me === null) {
    // The page asked for (a link from an email, a bookmark) opens after the sign-in.
    const wanted = path === SIGN_IN_PATH ? FIELD_PLANNER_PATH : location.pathname + location.search;
    return <SignInPage wanted={wanted} />;
  }
  if (path === SIGN_IN_PATH) {
    navigate(FIELD_PLANNER_PATH, true);
    return null;
  }
  return <Shell me={me} path={path} />;
}
