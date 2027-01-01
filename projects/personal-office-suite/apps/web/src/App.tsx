import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  getEngines,
  getSystemStatus,
  type SystemStatus,
} from './api/client';
import {
  engineExperience,
  filterEngines,
  isEngineId,
  summarizeEngines,
  type EngineDescriptor,
  type EngineId,
} from './domain/engineCatalog';

type Language = 'fa' | 'en';
type View = 'dashboard' | EngineId;
type IconName = 'dashboard' | 'word' | 'excel' | 'powerpoint' | 'outlook' | 'onenote' | 'access' | 'search' | 'refresh' | 'chevron' | 'language' | 'menu' | 'lock' | 'check' | 'alert' | 'file' | 'grid';

const engineOrder: EngineId[] = [
  'word',
  'excel',
  'powerpoint',
  'outlook',
  'onenote',
  'access',
];

const engineTitles: Record<EngineId, { fa: string; en: string }> = {
  word: { fa: 'واژه‌پرداز', en: 'Word' },
  excel: { fa: 'صفحه‌گسترده', en: 'Excel' },
  powerpoint: { fa: 'ارائه', en: 'PowerPoint' },
  outlook: { fa: 'ایمیل و تقویم', en: 'Outlook' },
  onenote: { fa: 'دفتر یادداشت', en: 'OneNote' },
  access: { fa: 'پایگاه داده', en: 'Access' },
};

const text = {
  fa: {
    suite: 'مجموعه آفیس شخصی',
    workspace: 'فضای کاری',
    overview: 'نمای کلی',
    engines: 'موتورهای برنامه',
    dashboard: 'داشبورد',
    search: 'جست‌وجوی موتور یا قابلیت…',
    refresh: 'به‌روزرسانی',
    language: 'English',
    system: 'وضعیت سامانه',
    apiConnected: 'اتصال API برقرار است',
    apiUnavailable: 'API در دسترس نیست',
    loading: 'در حال دریافت وضعیت واقعی سرویس…',
    retry: 'تلاش مجدد',
    product: 'محیط یکپارچه بهره‌وری',
    overviewTitle: 'نمای کلی فضای کاری',
    overviewSubtitle: 'وضعیت سرویس و قابلیت‌های ثبت‌شده را از API مشاهده کنید.',
    registered: 'موتور ثبت‌شده',
    partial: 'پیاده‌سازی محدود',
    verified: 'تأییدشده',
    planned: 'برنامه‌ریزی‌شده',
    engineCatalog: 'کاتالوگ موتورهای برنامه',
    engineCatalogSubtitle: 'وضعیت و محدوده قابلیت‌ها بر اساس کد و آزمون‌های ثبت‌شده.',
    openDetails: 'مشاهده جزئیات',
    noResults: 'موتوری با این عبارت پیدا نشد.',
    noData: 'هنوز داده‌ای از API دریافت نشده است.',
    apiError: 'ارتباط با API برقرار نشد. وضعیت سرویس را بررسی کنید و دوباره تلاش کنید.',
    details: 'جزئیات موتور',
    format: 'قالب بومی این برش',
    verifiedCapabilities: 'قابلیت‌های پیاده‌سازی و آزمون‌شده',
    unavailableCapabilities: 'قابلیت‌های هنوز پیاده‌سازی‌نشده',
    limitation: 'مرز سازگاری',
    notReady: 'ویرایشگر هنوز برای این موتور فعال نیست',
    editorDisabled: 'تا آماده‌شدن API عملیاتی و ذخیره‌سازی امن، عملیات ساخت و ویرایش غیرفعال است.',
    back: 'بازگشت به نمای کلی',
    phase: 'مرحله سرویس',
    apiVersion: 'نسخه API',
    lifecycle: 'چرخه عمر',
    noOfficeParity: 'وضعیت «پیاده‌سازی محدود» به معنی سازگاری کامل با Microsoft Office نیست.',
    featureNotice: 'این رابط فعلاً داشبورد وضعیت و کاتالوگ قابلیت‌هاست؛ ویرایشگرهای تعاملی و چرخه کامل اسناد هنوز در دست ساخت‌اند.',
    footer: 'نسخه پایه فضای کاری • اتصال فقط‌خواندنی به API',
    count: 'تعداد',
    menu: 'بازکردن منو',
    closeMenu: 'بستن منو',
  },
  en: {
    suite: 'Personal Office Suite',
    workspace: 'Workspace',
    overview: 'Overview',
    engines: 'Application engines',
    dashboard: 'Dashboard',
    search: 'Search engines or capabilities…',
    refresh: 'Refresh',
    language: 'فارسی',
    system: 'System status',
    apiConnected: 'API connected',
    apiUnavailable: 'API unavailable',
    loading: 'Loading live service status…',
    retry: 'Retry',
    product: 'Unified productivity workspace',
    overviewTitle: 'Workspace overview',
    overviewSubtitle: 'Live service status and registered capabilities from the API.',
    registered: 'Registered engines',
    partial: 'Partial',
    verified: 'Verified',
    planned: 'Planned',
    engineCatalog: 'Application engine catalog',
    engineCatalogSubtitle: 'Lifecycle and capability boundaries based on source and test evidence.',
    openDetails: 'View details',
    noResults: 'No engine matches this search.',
    noData: 'No data has been received from the API yet.',
    apiError: 'Could not reach the API. Check the service and retry.',
    details: 'Engine details',
    format: 'Native format for this slice',
    verifiedCapabilities: 'Implemented and tested capabilities',
    unavailableCapabilities: 'Not yet implemented',
    limitation: 'Compatibility boundary',
    notReady: 'Editor is not enabled for this engine',
    editorDisabled: 'Create and edit actions remain disabled until operational APIs and safe persistence are available.',
    back: 'Back to overview',
    phase: 'Service phase',
    apiVersion: 'API version',
    lifecycle: 'Lifecycle',
    noOfficeParity: 'A “Partial” lifecycle status does not mean full Microsoft Office compatibility.',
    featureNotice: 'This interface is currently a status dashboard and capability catalog; interactive editors and full document workflows are still under development.',
    footer: 'Workspace foundation • read-only API integration',
    count: 'Count',
    menu: 'Open navigation',
    closeMenu: 'Close navigation',
  },
} satisfies Record<Language, Record<string, string>>;

function Icon({ name, size = 20 }: { name: IconName; size?: number }) {
  const common = {
    width: size,
    height: size,
    viewBox: '0 0 24 24',
    fill: 'none',
    stroke: 'currentColor',
    strokeWidth: 1.8,
    strokeLinecap: 'round' as const,
    strokeLinejoin: 'round' as const,
    'aria-hidden': true as const,
  };

  switch (name) {
    case 'dashboard':
    case 'grid':
      return (
        <svg {...common}>
          <rect x="3" y="3" width="7" height="7" rx="1.5" />
          <rect x="14" y="3" width="7" height="7" rx="1.5" />
          <rect x="3" y="14" width="7" height="7" rx="1.5" />
          <rect x="14" y="14" width="7" height="7" rx="1.5" />
        </svg>
      );
    case 'word':
      return (
        <svg {...common}>
          <path d="M6 3.5h8l4 4V21H6z" />
          <path d="M14 3.5V8h4M9 12h6M9 15.5h6M9 19h4" />
        </svg>
      );
    case 'excel':
      return (
        <svg {...common}>
          <rect x="3" y="4" width="18" height="16" rx="2" />
          <path d="M3 10h18M9 4v16M15 10v10M5.5 13.5l2 2m0-2-2 2" />
        </svg>
      );
    case 'powerpoint':
      return (
        <svg {...common}>
          <rect x="3" y="4" width="18" height="16" rx="2" />
          <path d="M3 8h18M7 13h3a2 2 0 0 1 0 4H7zM7 13v7" />
        </svg>
      );
    case 'outlook':
      return (
        <svg {...common}>
          <rect x="3" y="5" width="18" height="14" rx="2" />
          <path d="m4 7 8 6 8-6M12 13v6" />
        </svg>
      );
    case 'onenote':
      return (
        <svg {...common}>
          <path d="M5 4h14v16H5zM8 8h8M8 12h8M8 16h5" />
          <path d="M3 6v12" />
        </svg>
      );
    case 'access':
      return (
        <svg {...common}>
          <ellipse cx="12" cy="5" rx="8" ry="2.5" />
          <path d="M4 5v14c0 1.4 3.6 2.5 8 2.5s8-1.1 8-2.5V5M4 12c0 1.4 3.6 2.5 8 2.5s8-1.1 8-2.5" />
        </svg>
      );
    case 'search':
      return (
        <svg {...common}>
          <circle cx="10.8" cy="10.8" r="6.8" />
          <path d="m16 16 5 5" />
        </svg>
      );
    case 'refresh':
      return (
        <svg {...common}>
          <path d="M20 7v5h-5M4 17v-5h5" />
          <path d="M6.2 9A6.8 6.8 0 0 1 18 6l2 2M4 16l2 2a6.8 6.8 0 0 0 11.8-3" />
        </svg>
      );
    case 'chevron':
      return (
        <svg {...common}>
          <path d="m9 18 6-6-6-6" />
        </svg>
      );
    case 'language':
      return (
        <svg {...common}>
          <circle cx="12" cy="12" r="9" />
          <path d="M3 12h18M12 3a15 15 0 0 1 0 18M12 3a15 15 0 0 0 0 18" />
        </svg>
      );
    case 'menu':
      return (
        <svg {...common}>
          <path d="M4 6h16M4 12h16M4 18h16" />
        </svg>
      );
    case 'lock':
      return (
        <svg {...common}>
          <rect x="4" y="10" width="16" height="11" rx="2" />
          <path d="M8 10V7a4 4 0 0 1 8 0v3M12 14v3" />
        </svg>
      );
    case 'check':
      return (
        <svg {...common}>
          <path d="m5 12 4 4L19 6" />
        </svg>
      );
    case 'alert':
      return (
        <svg {...common}>
          <path d="M12 3 2.8 20h18.4zM12 9v5M12 17.5v.1" />
        </svg>
      );
    case 'file':
      return (
        <svg {...common}>
          <path d="M6 3.5h8l4 4V21H6zM14 3.5V8h4M9 13h6M9 16.5h6" />
        </svg>
      );
    default:
      return null;
  }
}

function StatusPill({ status, language }: { status: string; language: Language }) {
  const labels: Record<string, { fa: string; en: string; className: string }> = {
    partial: { fa: 'پیاده‌سازی محدود', en: 'Partial', className: 'status-partial' },
    verified: { fa: 'تأییدشده', en: 'Verified', className: 'status-verified' },
    planned: { fa: 'برنامه‌ریزی‌شده', en: 'Planned', className: 'status-planned' },
  };
  const item = labels[status] ?? {
    fa: status,
    en: status,
    className: 'status-unknown',
  };

  return (
    <span className={\`status-pill \${item.className}\`}>
      <span className="status-dot" />
      {language === 'fa' ? item.fa : item.en}
    </span>
  );
}

function EngineIcon({ id }: { id: string }) {
  const iconName: Record<string, IconName> = {
    word: 'word',
    excel: 'excel',
    powerpoint: 'powerpoint',
    outlook: 'outlook',
    onenote: 'onenote',
    access: 'access',
  };
  const name = iconName[id] ?? 'file';
  return (
    <span className={\`engine-icon engine-icon-\${id}\`}>
      <Icon name={name} size={22} />
    </span>
  );
}

function App() {
  const [language, setLanguage] = useState<Language>('fa');
  const [engines, setEngines] = useState<EngineDescriptor[]>([]);
  const [system, setSystem] = useState<SystemStatus | null>(null);
  const [activeView, setActiveView] = useState<View>('dashboard');
  const [search, setSearch] = useState('');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [mobileNavOpen, setMobileNavOpen] = useState(false);
  const searchRef = useRef<HTMLInputElement>(null);

  const t = text[language];
  const direction = language === 'fa' ? 'rtl' : 'ltr';

  const loadData = useCallback(async (signal: AbortSignal) => {
    setLoading(true);
    setError('');
    try {
      const [nextSystem, nextEngines] = await Promise.all([
        getSystemStatus(signal),
        getEngines(signal),
      ]);
      if (!Array.isArray(nextEngines)) {
        throw new Error('API contract mismatch: engine discovery list is missing.');
      }
      if (nextSystem.engines) {
        const endpointIds = nextEngines.map((engine) => engine.id).sort();
        const statusIds = nextSystem.engines.map((engine) => engine.id).sort();
        if (endpointIds.join('|') !== statusIds.join('|')) {
          throw new Error('API contract mismatch: engine discovery responses disagree.');
        }
      }
      setSystem(nextSystem);
      setEngines(nextEngines);
    } catch (reason) {
      if (reason instanceof DOMException && reason.name === 'AbortError') return;
      setSystem(null);
      setEngines([]);
      setError(reason instanceof Error ? reason.message : 'Unknown API error.');
    } finally {
      if (!signal.aborted || signal.reason instanceof DOMException && signal.reason.name === 'TimeoutError') {
        setLoading(false);
      }
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    const timeout = window.setTimeout(
      () => controller.abort(new DOMException('API request timed out.', 'TimeoutError')),
      10_000,
    );
    void loadData(controller.signal);
    return () => {
      window.clearTimeout(timeout);
      controller.abort();
    };
  }, [loadData]);

  const refresh = () => {
    const controller = new AbortController();
    const timeout = window.setTimeout(
      () => controller.abort(new DOMException('API request timed out.', 'TimeoutError')),
      10_000,
    );
    void loadData(controller.signal).finally(() => window.clearTimeout(timeout));
  };

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      const target = event.target;
      const isTypingTarget =
        target instanceof HTMLInputElement ||
        target instanceof HTMLTextAreaElement ||
        (target instanceof HTMLElement && target.isContentEditable);
      if (event.key === '/' && !event.altKey && !event.ctrlKey && !event.metaKey && !isTypingTarget) {
        event.preventDefault();
        searchRef.current?.focus();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, []);

  const filteredEngines = useMemo(
    () => filterEngines(engines, search),
    [engines, search],
  );
  const counts = summarizeEngines(engines);
  const selectedEngine = activeView !== 'dashboard' && isEngineId(activeView)
    ? engines.find((engine) => engine.id === activeView)
    : undefined;
  const selectedExperience = selectedEngine && isEngineId(selectedEngine.id)
    ? engineExperience[selectedEngine.id]
    : undefined;

  const navigate = (view: View) => {
    setActiveView(view);
    setMobileNavOpen(false);
    setSearch('');
  };

  const renderEngineCard = (engine: EngineDescriptor) => (
    <button
      className="engine-card"
      key={engine.id}
      type="button"
      onClick={() => isEngineId(engine.id) && navigate(engine.id)}
      aria-label={\`\${engine.displayName}: \${t.openDetails}\`}
    >
      <div className="engine-card-top">
        <EngineIcon id={engine.id} />
        <StatusPill status={engine.lifecycleStatus} language={language} />
      </div>
      <div className="engine-card-title">{engine.displayName}</div>
      <p className="engine-card-description">{engine.description}</p>
      <span className="engine-card-bottom">
        <span>{t.openDetails}</span>
        <Icon name="chevron" size={17} />
      </span>
    </button>
  );

  return (
    <div className="app-shell" dir={direction}>
      <a className="skip-link" href="#main-content">
        {language === 'fa' ? 'رفتن به محتوای اصلی' : 'Skip to main content'}
      </a>

      <aside className={\`sidebar \${mobileNavOpen ? 'sidebar-open' : ''}\`}>
        <div className="brand-lockup">
          <div className="brand-mark">P</div>
          <div>
            <div className="brand-name">{t.suite}</div>
            <div className="brand-caption">PERSONAL PRODUCTIVITY</div>
          </div>
          <button
            className="icon-button sidebar-close"
            type="button"
            onClick={() => setMobileNavOpen(false)}
            aria-label={t.closeMenu}
          >
            ×
          </button>
        </div>

        <div className="sidebar-group-label">{t.workspace}</div>
        <nav className="primary-nav" aria-label={t.workspace}>
          <button
            className={\`nav-item \${activeView === 'dashboard' ? 'nav-item-active' : ''}\`}
            type="button"
            onClick={() => navigate('dashboard')}
            aria-current={activeView === 'dashboard' ? 'page' : undefined}
          >
            <Icon name="dashboard" />
            <span>{t.overview}</span>
          </button>
        </nav>

        <div className="sidebar-group-heading">
          <span className="sidebar-group-label">{t.engines}</span>
          <span className="sidebar-count">{engines.length || '—'}</span>
        </div>
        <nav className="engine-nav" aria-label={t.engines}>
          {engineOrder.map((id) => {
            const engine = engines.find((item) => item.id === id);
            return (
              <button
                className={\`nav-item \${activeView === id ? 'nav-item-active' : ''}\`}
                key={id}
                type="button"
                onClick={() => navigate(id)}
                aria-current={activeView === id ? 'page' : undefined}
                disabled={!engine}
              >
                <EngineIcon id={id} />
                <span>{engineTitles[id][language]}</span>
                {engine?.lifecycleStatus === 'partial' ? (
                  <span className="nav-status" aria-label={t.partial}>•</span>
                ) : null}
              </button>
            );
          })}
        </nav>

        <div className="sidebar-spacer" />
        <div className="sidebar-system-card">
          <div className="sidebar-system-icon">
            <Icon name="lock" size={17} />
          </div>
          <div>
            <div className="sidebar-system-title">{t.system}</div>
            <div className="sidebar-system-caption">
              {system ? (language === 'fa' ? 'اتصال فقط‌خواندنی' : 'Read-only connection') : t.apiUnavailable}
            </div>
          </div>
          <span className={\`connection-indicator \${system ? 'is-connected' : 'is-disconnected'}\`} />
        </div>
        <div className="sidebar-footer">v{system?.apiVersion ?? '—'} · {t.footer}</div>
      </aside>

      {mobileNavOpen ? (
        <button
          className="mobile-scrim"
          type="button"
          aria-label={t.closeMenu}
          onClick={() => setMobileNavOpen(false)}
        />
      ) : null}

      <div className="main-column">
        <header className="topbar">
          <div className="topbar-leading">
            <button
              className="icon-button mobile-menu"
              type="button"
              onClick={() => setMobileNavOpen(true)}
              aria-label={t.menu}
            >
              <Icon name="menu" />
            </button>
            <div className="breadcrumb">
              <span>{t.workspace}</span>
              <Icon name="chevron" size={14} />
              <strong>
                {activeView === 'dashboard'
                  ? t.dashboard
                  : engineTitles[activeView][language]}
              </strong>
            </div>
          </div>

          <div className="topbar-actions">
            <label className="search-box">
              <Icon name="search" size={18} />
              <input
                ref={searchRef}
                type="search"
                value={search}
                onChange={(event) => {
                  setSearch(event.target.value);
                  setActiveView('dashboard');
                }}
                placeholder={t.search}
                aria-label={t.search}
              />
              <kbd>/</kbd>
            </label>
            <button
              className="icon-button language-button"
              type="button"
              onClick={() => setLanguage((current) => current === 'fa' ? 'en' : 'fa')}
              aria-label={t.language}
              title={t.language}
            >
              <Icon name="language" size={18} />
              <span>{t.language}</span>
            </button>
            <button
              className="icon-button refresh-button"
              type="button"
              onClick={refresh}
              disabled={loading}
              aria-label={t.refresh}
              title={t.refresh}
            >
              <Icon name="refresh" size={18} />
            </button>
          </div>
        </header>

        <main id="main-content" className="main-content">
          {error ? (
            <section className="api-alert" role="alert">
              <div className="alert-icon"><Icon name="alert" size={20} /></div>
              <div className="alert-content">
                <strong>{t.apiUnavailable}</strong>
                <p>{t.apiError}</p>
                <code>{error}</code>
              </div>
              <button className="button button-secondary" type="button" onClick={refresh}>
                {t.retry}
              </button>
            </section>
          ) : null}

          {activeView === 'dashboard' ? (
            <>
              <section className="page-heading">
                <div>
                  <div className="eyebrow">{t.product}</div>
                  <h1>{t.overviewTitle}</h1>
                  <p>{t.overviewSubtitle}</p>
                </div>
                <div className={\`api-state \${system ? 'api-state-online' : 'api-state-offline'}\`}>
                  <span className="api-state-dot" />
                  {loading ? t.loading : system ? t.apiConnected : t.apiUnavailable}
                </div>
              </section>

              <section className="metric-grid" aria-label={t.system}>
                <div className="metric-card metric-card-primary">
                  <div className="metric-icon"><Icon name="grid" size={20} /></div>
                  <div className="metric-label">{t.registered}</div>
                  <div className="metric-value">{loading ? '—' : counts.total}</div>
                  <div className="metric-note">{system?.productName ?? t.noData}</div>
                </div>
                <div className="metric-card">
                  <div className="metric-icon metric-icon-teal"><Icon name="check" size={20} /></div>
                  <div className="metric-label">{t.partial}</div>
                  <div className="metric-value">{loading ? '—' : counts.partial}</div>
                  <div className="metric-note">{t.noOfficeParity}</div>
                </div>
                <div className="metric-card">
                  <div className="metric-icon metric-icon-blue"><Icon name="file" size={20} /></div>
                  <div className="metric-label">{t.phase}</div>
                  <div className="metric-value metric-value-text">{system?.phase ?? '—'}</div>
                  <div className="metric-note">{t.apiVersion}: {system?.apiVersion ?? '—'}</div>
                </div>
              </section>

              <section className="section-heading">
                <div>
                  <h2>{t.engineCatalog}</h2>
                  <p>{t.engineCatalogSubtitle}</p>
                </div>
                <span className="section-count">{filteredEngines.length} / {engines.length}</span>
              </section>

              {loading && engines.length === 0 ? (
                <div className="empty-state">{t.loading}</div>
              ) : filteredEngines.length > 0 ? (
                <section className="engine-grid" aria-label={t.engineCatalog}>
                  {filteredEngines.map(renderEngineCard)}
                </section>
              ) : (
                <div className="empty-state">{search ? t.noResults : t.noData}</div>
              )}

              <section className="feature-notice">
                <div className="notice-icon"><Icon name="lock" size={18} /></div>
                <div>
                  <strong>{language === 'fa' ? 'شفافیت وضعیت قابلیت‌ها' : 'Evidence-based capability status'}</strong>
                  <p>{t.featureNotice}</p>
                </div>
              </section>
            </>
          ) : selectedEngine && selectedExperience ? (
            <>
              <section className="engine-detail-heading">
                <div className="engine-detail-title-group">
                  <EngineIcon id={selectedEngine.id} />
                  <div>
                    <div className="eyebrow">{t.details}</div>
                    <h1>{selectedEngine.displayName}</h1>
                    <p>{selectedEngine.description}</p>
                  </div>
                </div>
                <StatusPill status={selectedEngine.lifecycleStatus} language={language} />
              </section>

              <section className="detail-summary-grid">
                <div className="detail-summary-card">
                  <span>{t.format}</span>
                  <strong className="format-chip">{selectedExperience.fileFormat}</strong>
                </div>
                <div className="detail-summary-card">
                  <span>{t.lifecycle}</span>
                  <strong>{language === 'fa' ? 'پیاده‌سازی محدود' : 'Partial implementation'}</strong>
                </div>
                <div className="detail-summary-card">
                  <span>{t.apiVersion}</span>
                  <strong>{selectedEngine.contractVersion}</strong>
                </div>
              </section>

              <section className="detail-panel-grid">
                <div className="detail-panel detail-panel-verified">
                  <div className="detail-panel-heading">
                    <span className="panel-symbol panel-symbol-success"><Icon name="check" size={18} /></span>
                    <h2>{t.verifiedCapabilities}</h2>
                  </div>
                  <ul>
                    {selectedExperience.verified.map((item) => <li key={item}>{item}</li>)}
                  </ul>
                </div>
                <div className="detail-panel detail-panel-pending">
                  <div className="detail-panel-heading">
                    <span className="panel-symbol panel-symbol-warning"><Icon name="alert" size={18} /></span>
                    <h2>{t.unavailableCapabilities}</h2>
                  </div>
                  <ul>
                    {selectedExperience.unavailable.map((item) => <li key={item}>{item}</li>)}
                  </ul>
                </div>
              </section>

              <section className="compatibility-callout">
                <div className="notice-icon"><Icon name="alert" size={18} /></div>
                <div>
                  <strong>{t.limitation}</strong>
                  <p>{selectedExperience.boundary}</p>
                  <p className="compatibility-caution">{t.noOfficeParity}</p>
                </div>
              </section>

              <section className="editor-placeholder">
                <div className="editor-lock"><Icon name="lock" size={24} /></div>
                <div>
                  <strong>{t.notReady}</strong>
                  <p>{t.editorDisabled}</p>
                </div>
                <button className="button button-disabled" type="button" disabled>
                  {language === 'fa' ? 'ویرایشگر در دست ساخت' : 'Editor in development'}
                </button>
              </section>

              <button className="back-link" type="button" onClick={() => navigate('dashboard')}>
                <Icon name="chevron" size={16} />
                {t.back}
              </button>
            </>
          ) : (
            <section className="empty-state">
              {loading ? t.loading : t.noData}
            </section>
          )}
        </main>
      </div>
    </div>
  );
}

export default App;
