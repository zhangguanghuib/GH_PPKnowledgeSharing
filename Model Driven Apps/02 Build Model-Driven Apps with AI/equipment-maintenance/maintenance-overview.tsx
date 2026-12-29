import * as React from 'react';
import {
  Button, Card, Field, Input, MessageBar, MessageBarActions, MessageBarBody,
  Select, Spinner, Table, TableBody, TableCell, TableHeader, TableHeaderCell,
  TableRow, Text, Title1, Title2, makeStyles, tokens,
} from '@fluentui/react-components';
import type {
  DataTable, GeneratedComponentProps, ReadableTableRow, guanghui_equipment,
  guanghui_maintenancerequest, guanghui_workorder,
} from './RuntimeTypes';

type PageErrorKind = 'read' | 'write' | 'indeterminate' | 'network' | 'render';
type PageErrorView = {
  operation: string;
  message: string;
  fallbackKey: string;
  code?: string;
  kind: PageErrorKind;
  retry?: () => void;
};
type PageErrorTelemetry = {
  trackException?: (error: unknown, properties?: Record<string, unknown>) => void;
};

// The plan's display name for this page: a fixed literal, not the file name.
const PAGE_NAME = 'Maintenance Overview';

// The error copy of an English-only page. A localized page keeps these keys in its translations
// dictionary instead (references/localization.md). Keep the built-in keys only on a page that calls
// WhoAmI or RetrieveVersion.
const ERROR_COPY: Record<string, string> = {
  'error.read': 'Unable to load data. Please try again.',
  'error.write': 'The change could not be saved. Refresh before trying again.',
  'error.network': 'The request did not go through. You can try again.',
  'error.indeterminate': "We couldn't confirm this completed — refresh before retrying.",
  'error.render': 'This page hit a problem and could not render. Refresh the page.',
  'error.tryAgain': 'Try again',
};

function translate(key: string): string {
  return ERROR_COPY[key] || key;
}

// The page's one error reporter. It logs bounded diagnostics once and returns the view the failed
// operation stores; it never sets state, never calls retry, and reads only the named fields of a
// thrown value, each on its own, so a throwing getter leaves that one field empty.
function reportPageError(
  pageName: string,
  operation: string,
  code: unknown,
  message: unknown,
  kind: PageErrorKind,
  retry?: () => void,
  appInsights?: PageErrorTelemetry,
): PageErrorView {
  const fields: Record<string, unknown> = {};
  for (const path of ['code', 'errorCode', 'message', 'error.code', 'error.message']) {
    try {
      let value: unknown = message;
      for (const part of path.split('.')) {
        value = value !== null && typeof value === 'object' ? (value as Record<string, unknown>)[part] : undefined;
      }
      fields[path] = value;
    } catch {
      fields[path] = undefined;
    }
  }
  let normalizedCode = '';
  for (const candidate of [code, fields['code'], fields['errorCode'], fields['error.code']]) {
    const text = typeof candidate === 'string' ? candidate : typeof candidate === 'number' && Number.isFinite(candidate) ? String(candidate) : '';
    normalizedCode = text.replace(/[\s\u0000-\u001f\u007f-\u009f]+/g, ' ').trim().slice(0, 80);
    if (normalizedCode) break;
  }
  let normalizedMessage = '';
  for (const candidate of [message, fields['message'], fields['error.message']]) {
    const line = typeof candidate === 'string' ? candidate.trim().split(/[\r\n\u2028\u2029]/)[0].replace(/[\s\u0000-\u001f\u007f-\u009f]+/g, ' ').trim() : '';
    if (!line || /^\[object [^\]]*\]$/.test(line) || /^at\s.*(?::\d+:\d+\)?|\((?:native|<anonymous>)\))$/.test(line)) continue;
    normalizedMessage = line.length > 300 ? line.slice(0, 299) + '\u2026' : line;
    break;
  }
  console.error('[' + String(pageName).replace(/[\r\n\]]/g, '') + '] ' + operation + ' failed', { code: normalizedCode, message: normalizedMessage });
  const quiet = kind === 'indeterminate' || kind === 'render';
  const view: PageErrorView = { operation, message: quiet ? '' : normalizedMessage, fallbackKey: 'error.' + kind, kind };
  if (normalizedCode) view.code = normalizedCode;
  if (typeof retry === 'function' && (kind === 'read' || kind === 'network')) view.retry = retry;
  return view;
}

function PageErrorBar(props: { error: PageErrorView | null }) {
  const { error } = props;
  if (!error) return null;
  return (
    <MessageBar intent="error">
      <MessageBarBody>{error.message || translate(error.fallbackKey)}</MessageBarBody>
      {error.retry && (
        <MessageBarActions>
          <Button onClick={error.retry}>{translate('error.tryAgain')}</Button>
        </MessageBarActions>
      )}
    </MessageBar>
  );
}

// The page's one class component: it catches a render crash below it and shows a fixed message.
class PageErrorBoundary extends React.Component<
  { children: React.ReactNode; appInsights?: PageErrorTelemetry },
  { failed: boolean }
> {
  public state = { failed: false };

  public static getDerivedStateFromError(): { failed: boolean } {
    return { failed: true };
  }

  public componentDidCatch(error: Error): void {
    reportPageError(PAGE_NAME, 'render', undefined, error, 'render');
  }

  public render(): React.ReactNode {
    if (this.state.failed) {
      return (
        <MessageBar intent="error">
          <MessageBarBody>{translate('error.render')}</MessageBarBody>
        </MessageBar>
      );
    }
    return this.props.children;
  }
}

type Equipment = ReadableTableRow<guanghui_equipment>;
type Request = ReadableTableRow<guanghui_maintenancerequest>;
type WorkOrder = ReadableTableRow<guanghui_workorder>;
type EntityName = 'guanghui_equipment' | 'guanghui_maintenancerequest' | 'guanghui_workorder';
type Collection<T> = { rows: T[]; complete: boolean; reason: string };
type Snapshot = {
  equipment: Collection<Equipment>;
  requests: Collection<Request>;
  workOrders: Collection<WorkOrder>;
  loadedAt: number;
};
type RecordView = {
  id: string;
  entity: EntityName;
  name: string;
  equipment: string;
  priority: string;
  priorityValue: number;
  status: string;
  due: string;
  location: string;
  assetTag: string;
  owner: string;
};
type LoadState = { snapshot: Snapshot | null; loading: boolean; error: PageErrorView | null };
type SortField = 'name' | 'equipment' | 'priority' | 'status' | 'due' | 'location';

const CACHE_KEY = '__ppMaintenanceOverview_allVerifiedFields_v1_cache';
const INFLIGHT_KEY = '__ppMaintenanceOverview_allVerifiedFields_v1_inflight';
const winStore = window as unknown as Record<string, unknown>;
const CACHE_TTL = 30000;
const MAX_PAGES = 100;
const PAGE_SIZE = 25;

// Numeric values below are verified in RuntimeTypes, not inferred from statecode.
const EQUIPMENT_STATUS: Record<number, string> = {
  100000000: 'Operational', 100000001: 'Needs Maintenance', 100000002: 'Out of Service',
};
const REQUEST_STATUS: Record<number, string> = {
  100000000: 'New', 100000001: 'Triaged', 100000002: 'In Progress',
  100000003: 'Resolved', 100000004: 'Cancelled',
};
const WORK_STATUS: Record<number, string> = {
  100000000: 'Open', 100000001: 'In Progress', 100000002: 'On Hold',
  100000003: 'Completed', 100000004: 'Cancelled',
};
const PRIORITY: Record<number, string> = {
  100000000: 'Low', 100000001: 'Normal', 100000002: 'High', 100000003: 'Critical',
};

const useStyles = makeStyles({
  root: {
    height: '100%', overflowY: 'auto', boxSizing: 'border-box',
    padding: tokens.spacingHorizontalXL, display: 'flex', flexDirection: 'column',
    gap: tokens.spacingVerticalL, color: tokens.colorNeutralForeground1,
    backgroundColor: tokens.colorNeutralBackground2,
  },
  header: {
    display: 'flex', flexWrap: 'wrap', justifyContent: 'space-between',
    alignItems: 'center', gap: tokens.spacingHorizontalM, flexShrink: 0,
  },
  heading: { display: 'flex', flexDirection: 'column', gap: tokens.spacingVerticalS },
  metrics: {
    display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(12rem, 1fr))',
    gap: tokens.spacingHorizontalM, flexShrink: 0,
  },
  card: { flexShrink: 0 },
  metric: { fontSize: tokens.fontSizeHero700, lineHeight: tokens.lineHeightHero700, fontWeight: tokens.fontWeightSemibold },
  controls: { display: 'flex', flexWrap: 'wrap', gap: tokens.spacingHorizontalM, alignItems: 'end' },
  search: { flexGrow: 1, minWidth: '10rem' },
  tableWrap: { overflowX: 'auto', flexShrink: 0 },
  table: { minWidth: '48rem' },
  footer: { display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: tokens.spacingHorizontalM, justifyContent: 'space-between' },
  muted: { color: tokens.colorNeutralForeground2 },
  empty: { padding: tokens.spacingVerticalL },
  recordButton: { textAlign: 'left', justifyContent: 'flex-start', whiteSpace: 'normal' },
});

function pad(value: number): string {
  return String(value).padStart(2, '0');
}

function localCalendarDate(): string {
  const now = new Date();
  return now.getFullYear() + '-' + pad(now.getMonth() + 1) + '-' + pad(now.getDate());
}

// DateOnly retains its serialized calendar components; it is never shifted to local time.
function dateOnly(value: unknown): string {
  const raw = value instanceof Date
    ? (Number.isFinite(value.getTime()) ? value.toISOString() : '')
    : typeof value === 'string' ? value : '';
  const match = /^(\d{4})-(\d{2})-(\d{2})(?:$|T)/.exec(raw);
  if (!match) return '';
  const key = match[1] + '-' + match[2] + '-' + match[3];
  const parsed = new Date(key + 'T00:00:00Z');
  return Number.isFinite(parsed.getTime()) && parsed.toISOString().slice(0, 10) === key ? key : '';
}

function prettyDate(key: string): string {
  return key ? new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(key + 'T00:00:00Z')) : 'Not set';
}

function choice(value: unknown, labels: Record<number, string>, formatted?: string): string {
  if (formatted) return formatted;
  return typeof value === 'number' ? labels[value] || 'Unknown (' + value + ')' : 'Not set';
}

function isOpen(status: unknown): boolean {
  return status !== 100000003 && status !== 100000004;
}

function isOverdue(value: unknown, status: unknown, today: string): boolean {
  const due = dateOnly(value);
  return !!due && due < today && isOpen(status);
}

function cachedSnapshot(): Snapshot | undefined {
  const cached = winStore[CACHE_KEY] as Snapshot | undefined;
  return cached && Date.now() - cached.loadedAt < CACHE_TTL ? cached : undefined;
}

async function collectPages<T>(first: DataTable<T>, key: (row: T) => string): Promise<Collection<T>> {
  let page = first;
  let pages = 0;
  const unique = new Map<string, T>();
  while (true) {
    const before = unique.size;
    page.rows.forEach((row) => unique.set(key(row), row));
    pages += 1;
    if (!page.hasMoreRows) return { rows: Array.from(unique.values()), complete: true, reason: '' };
    if (pages >= MAX_PAGES || typeof page.loadMoreRows !== 'function' || (pages > 1 && unique.size === before)) {
      return {
        rows: Array.from(unique.values()), complete: false,
        reason: pages >= MAX_PAGES ? 'The 100-page safety limit was reached.'
          : typeof page.loadMoreRows !== 'function' ? 'The player did not supply a continuation.'
          : 'Pagination stopped because it returned no new records.',
      };
    }
    page = await page.loadMoreRows();
  }
}

async function fetchSnapshot(dataApi: GeneratedComponentProps['dataApi']): Promise<Snapshot> {
  // Read only recorded tables and fields. Display-only equipment lookup labels need no join.
  const [equipment, requests, workOrders] = await Promise.all([
    dataApi.queryTable('guanghui_equipment', {
      select: ['guanghui_equipmentid', 'guanghui_name', 'guanghui_assettag', 'guanghui_location', 'guanghui_status'],
      filter: 'statecode eq 0',
      pageSize: 500, orderBy: 'guanghui_equipmentid asc',
    }).then((page) => collectPages(page, (row) => row.guanghui_equipmentid)),
    dataApi.queryTable('guanghui_maintenancerequest', {
      select: ['guanghui_maintenancerequestid', 'guanghui_name', '_guanghui_equipmentid_value', 'guanghui_priority', 'guanghui_status', 'guanghui_duedate'],
      filter: 'statecode eq 0',
      pageSize: 500, orderBy: 'guanghui_maintenancerequestid asc',
    }).then((page) => collectPages(page, (row) => row.guanghui_maintenancerequestid)),
    dataApi.queryTable('guanghui_workorder', {
      select: ['guanghui_workorderid', 'guanghui_name', 'guanghui_summary', '_ownerid_value', '_guanghui_equipmentid_value', 'guanghui_priority', 'guanghui_status', 'guanghui_duedate'],
      filter: 'statecode eq 0',
      pageSize: 500, orderBy: 'guanghui_workorderid asc',
    }).then((page) => collectPages(page, (row) => row.guanghui_workorderid)),
  ]);
  return { equipment, requests, workOrders, loadedAt: Date.now() };
}

function equipmentView(row: Equipment): RecordView {
  return {
    id: row.guanghui_equipmentid, entity: 'guanghui_equipment',
    name: row.guanghui_name || 'Unnamed equipment', equipment: '', priority: '',
    priorityValue: -1, status: choice(row.guanghui_status, EQUIPMENT_STATUS, row['guanghui_status@OData.Community.Display.V1.FormattedValue']),
    due: '', location: row.guanghui_location || 'Not set', assetTag: row.guanghui_assettag || 'Not set', owner: '',
  };
}

function taskView(row: Request | WorkOrder, entity: 'guanghui_maintenancerequest' | 'guanghui_workorder'): RecordView {
  const workOrder = 'guanghui_workorderid' in row ? row : undefined;
  const id = 'guanghui_workorderid' in row ? row.guanghui_workorderid : row.guanghui_maintenancerequestid;
  return {
    id, entity, name: (row.guanghui_name || 'Unnamed record') + (workOrder?.guanghui_summary ? ' · ' + workOrder.guanghui_summary : ''),
    equipment: row['_guanghui_equipmentid_value@OData.Community.Display.V1.FormattedValue']
      || (row._guanghui_equipmentid_value ? 'Name unavailable' : 'Not set'),
    priority: choice(row.guanghui_priority, PRIORITY, row['guanghui_priority@OData.Community.Display.V1.FormattedValue']),
    priorityValue: typeof row.guanghui_priority === 'number' ? row.guanghui_priority : -1,
    status: choice(row.guanghui_status, entity === 'guanghui_workorder' ? WORK_STATUS : REQUEST_STATUS, row['guanghui_status@OData.Community.Display.V1.FormattedValue']),
    due: dateOnly(row.guanghui_duedate), location: '', assetTag: '',
    owner: workOrder
      ? workOrder['_ownerid_value@OData.Community.Display.V1.FormattedValue']
        || (workOrder._ownerid_value ? 'Name unavailable' : 'Not set')
      : '',
  };
}

function Metric(props: { label: string; count?: number; complete: boolean; loading: boolean }) {
  const styles = useStyles();
  return (
    <Card className={styles.card}>
      <Text>{props.label}</Text>
      <Text className={styles.metric}>
        {props.loading ? 'Loading' : props.count === undefined ? 'Unavailable' : (props.complete ? '' : '≥ ') + props.count.toLocaleString()}
      </Text>
      <Text size={200} className={styles.muted}>
        {props.loading ? 'Reading accessible records' : props.count === undefined ? 'Read not completed' : props.complete ? 'All accessible records read' : 'Lower bound · incomplete read'}
      </Text>
    </Card>
  );
}

function RecordList(props: {
  title: string; rows: RecordView[]; complete: boolean; reason: string;
  equipment?: boolean; workOrders?: boolean; onOpen: (row: RecordView) => Promise<void>;
}) {
  const styles = useStyles();
  const [search, setSearch] = React.useState('');
  const [status, setStatus] = React.useState('');
  const [priority, setPriority] = React.useState('');
  const [sort, setSort] = React.useState<SortField>(props.equipment ? 'name' : 'due');
  const [descending, setDescending] = React.useState(false);
  const [page, setPage] = React.useState(0);
  const statuses = Array.from(new Set(props.rows.map((row) => row.status))).sort();
  const priorities = Array.from(new Set(props.rows.map((row) => row.priority))).sort();
  const filtered = React.useMemo(() => {
    const term = search.trim().toLocaleLowerCase();
    return props.rows.filter((row) =>
      (!status || row.status === status) && (!priority || row.priority === priority)
      && (!term || [row.name, row.equipment, row.status, row.priority, row.assetTag, row.location, row.due].join(' ').toLocaleLowerCase().includes(term)),
    ).sort((a, b) => {
      const compared = sort === 'priority' ? a.priorityValue - b.priorityValue : a[sort].localeCompare(b[sort]);
      return (descending ? -compared : compared) || a.id.localeCompare(b.id);
    });
  }, [props.rows, search, status, priority, sort, descending]);
  const pages = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
  const currentPage = Math.min(page, pages - 1);
  const visible = filtered.slice(currentPage * PAGE_SIZE, (currentPage + 1) * PAGE_SIZE);
  return (
    <Card className={styles.card}>
      <Title2 as="h2">{props.title}</Title2>
      {!props.complete && <MessageBar intent="warning"><MessageBarBody>
        Incomplete list. {props.reason} Counts are lower bounds; missing records may also match your filters.
      </MessageBarBody></MessageBar>}
      <div className={styles.controls}>
        <Field label="Search loaded records" className={styles.search}>
          <Input value={search} onChange={(_, data) => { setSearch(data.value); setPage(0); }} aria-label={'Search ' + props.title} />
        </Field>
        <Field label="Status">
          <Select value={status} aria-label={'Filter status in ' + props.title} onChange={(_, data) => { setStatus(data.value); setPage(0); }}>
            <option value="">All statuses</option>
            {statuses.map((value) => <option key={value} value={value}>{value}</option>)}
          </Select>
        </Field>
        {!props.equipment && <Field label="Priority">
          <Select value={priority} aria-label={'Filter priority in ' + props.title} onChange={(_, data) => { setPriority(data.value); setPage(0); }}>
            <option value="">All priorities</option>
            {priorities.map((value) => <option key={value} value={value}>{value}</option>)}
          </Select>
        </Field>}
        <Field label="Sort by">
          <Select value={sort} aria-label={'Sort ' + props.title} onChange={(_, data) => { setSort(data.value as SortField); setPage(0); }}>
            <option value="name">Name</option><option value="status">Status</option>
            {props.equipment ? <option value="location">Location</option> : <>
              <option value="due">Due date</option><option value="priority">Priority</option><option value="equipment">Equipment</option>
            </>}
          </Select>
        </Field>
        <Button onClick={() => { setDescending(!descending); setPage(0); }} aria-label={'Change sort direction in ' + props.title}>
          {descending ? 'Descending' : 'Ascending'}
        </Button>
      </div>
      {filtered.length === 0 ? <Text className={styles.empty}>
        {props.rows.length > 0 ? 'No loaded records match these filters.'
          : props.complete ? 'No accessible records meet these criteria.' : 'No matching records in the pages read. This is not a complete result.'}
      </Text> : <div className={styles.tableWrap}>
        <Table aria-label={props.title} className={styles.table}>
          <TableHeader><TableRow>
            <TableHeaderCell>Name · open native record</TableHeaderCell>
            {props.equipment ? <><TableHeaderCell>Asset tag</TableHeaderCell><TableHeaderCell>Location</TableHeaderCell></>
              : <><TableHeaderCell>Equipment</TableHeaderCell><TableHeaderCell>Priority</TableHeaderCell></>}
            <TableHeaderCell>Status</TableHeaderCell>
            {!props.equipment && <TableHeaderCell>Due date</TableHeaderCell>}
            {props.workOrders && <TableHeaderCell>Owner</TableHeaderCell>}
          </TableRow></TableHeader>
          <TableBody>{visible.map((row) => <TableRow key={row.id}>
            <TableCell><Button appearance="subtle" className={styles.recordButton} onClick={() => { void props.onOpen(row); }} aria-label={'Open ' + row.name}>{row.name}</Button></TableCell>
            {props.equipment ? <><TableCell>{row.assetTag}</TableCell><TableCell>{row.location}</TableCell></>
              : <><TableCell>{row.equipment}</TableCell><TableCell>{row.priority}</TableCell></>}
            <TableCell>{row.status}</TableCell>
            {!props.equipment && <TableCell>{prettyDate(row.due)}</TableCell>}
            {props.workOrders && <TableCell>{row.owner}</TableCell>}
          </TableRow>)}</TableBody>
        </Table>
      </div>}
      <div className={styles.footer}>
        <Text size={200} aria-live="polite">
          {filtered.length.toLocaleString()} matching loaded records · {props.rows.length.toLocaleString()} in this list
          {filtered.length > 0 ? ' · Showing ' + (currentPage * PAGE_SIZE + 1) + '–' + Math.min((currentPage + 1) * PAGE_SIZE, filtered.length) : ''}
        </Text>
        <div>
          <Button disabled={currentPage === 0} onClick={() => setPage(currentPage - 1)} aria-label={'Previous page of ' + props.title}>Previous</Button>
          <Text> Page {currentPage + 1} of {pages} </Text>
          <Button disabled={currentPage >= pages - 1} onClick={() => setPage(currentPage + 1)} aria-label={'Next page of ' + props.title}>Next</Button>
        </div>
      </div>
    </Card>
  );
}

function PageBody(props: GeneratedComponentProps) {
  const { dataApi, pageInput } = props;
  void pageInput;
  const styles = useStyles();
  const dataReady = !!dataApi;
  const [reloadKey, setReloadKey] = React.useState(0);
  const [today, setToday] = React.useState(localCalendarDate);
  const [navigationError, setNavigationError] = React.useState<PageErrorView | null>(null);
  const [data, setData] = React.useState<LoadState>(() => {
    const snapshot = cachedSnapshot();
    return { snapshot: snapshot || null, loading: !snapshot, error: null };
  });

  function retryLoad() {
    delete winStore[CACHE_KEY];
    delete winStore[INFLIGHT_KEY];
    setData({ snapshot: null, loading: true, error: null });
    setReloadKey((value) => value + 1);
  }

  React.useEffect(() => {
    const now = new Date();
    const midnight = new Date(now.getFullYear(), now.getMonth(), now.getDate() + 1);
    const timer = window.setTimeout(() => setToday(localCalendarDate()), midnight.getTime() - now.getTime() + 50);
    function updateDay() { setToday(localCalendarDate()); }
    window.addEventListener('focus', updateDay);
    return () => { window.clearTimeout(timer); window.removeEventListener('focus', updateDay); };
  }, [today]);

  React.useEffect(() => {
    if (!dataReady) return;
    const cached = cachedSnapshot();
    if (cached) {
      setData({ snapshot: cached, loading: false, error: null });
      return;
    }
    let cancelled = false;
    let inflight = winStore[INFLIGHT_KEY] as Promise<Snapshot> | undefined;
    if (!inflight) {
      inflight = fetchSnapshot(dataApi).then((snapshot) => {
        if (winStore[INFLIGHT_KEY] === inflight) winStore[CACHE_KEY] = snapshot;
        return snapshot;
      }).finally(() => {
        if (winStore[INFLIGHT_KEY] === inflight) delete winStore[INFLIGHT_KEY];
      });
      winStore[INFLIGHT_KEY] = inflight;
    }
    inflight.then((snapshot) => {
      if (!cancelled) setData({ snapshot, loading: false, error: null });
    }).catch((error) => {
      if (!cancelled) setData({ snapshot: null, loading: false, error: reportPageError(PAGE_NAME, 'loadOverview', undefined, error, 'read', retryLoad) });
    });
    return () => { cancelled = true; };
    // The host changes the DataAPI reference each render; depend only on readiness and refresh.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [dataReady, reloadKey]);

  async function openRecord(row: RecordView): Promise<void> {
    try {
      const host = window as Window & {
        Xrm?: { Navigation?: { navigateTo?: (
          input: { pageType: 'entityrecord'; entityName: EntityName; entityId: string },
          options: { target: number },
        ) => Promise<unknown> } };
      };
      const navigation = host.Xrm?.Navigation;
      if (!navigation || typeof navigation.navigateTo !== 'function') throw new Error('Native record navigation is unavailable in this player.');
      await navigation.navigateTo({ pageType: 'entityrecord', entityName: row.entity, entityId: row.id }, { target: 1 });
      setNavigationError(null);
    } catch (error) {
      setNavigationError(reportPageError(PAGE_NAME, 'openRecord', undefined, error, 'read'));
    }
  }

  const snapshot = data.snapshot;
  const equipment = React.useMemo(() => snapshot?.equipment.rows
    .filter((row) => row.guanghui_status === 100000001 || row.guanghui_status === 100000002).map(equipmentView) || [], [snapshot]);
  const openRequests = React.useMemo(() => snapshot?.requests.rows.filter((row) => isOpen(row.guanghui_status)) || [], [snapshot]);
  const openWorkOrders = React.useMemo(() => snapshot?.workOrders.rows.filter((row) => isOpen(row.guanghui_status)) || [], [snapshot]);
  const overdueRequests = React.useMemo(() => openRequests
    .filter((row) => isOverdue(row.guanghui_duedate, row.guanghui_status, today))
    .map((row) => taskView(row, 'guanghui_maintenancerequest')), [openRequests, today]);
  const overdueWorkOrders = React.useMemo(() => openWorkOrders
    .filter((row) => isOverdue(row.guanghui_duedate, row.guanghui_status, today))
    .map((row) => taskView(row, 'guanghui_workorder')), [openWorkOrders, today]);

  return (
    <main className={styles.root} aria-label="Maintenance overview">
      <header className={styles.header}>
        <div className={styles.heading}>
          <Title1 as="h1">Maintenance overview</Title1>
          <Text>Accessible maintenance work · limited to your existing Dataverse access</Text>
        </div>
        <Button appearance="primary" onClick={retryLoad} disabled={data.loading}>Refresh</Button>
      </header>
      <Text className={styles.muted}>
        Overdue means a due date before {prettyDate(today)} (your current calendar date), excluding resolved or cancelled requests and completed or cancelled work orders. Null due dates are not overdue.
      </Text>
      <PageErrorBar error={data.error} />
      <PageErrorBar error={navigationError} />
      <MessageBar intent="info"><MessageBarBody>
        Open a native record to update it or use its standard Assign action, where your permissions allow.
        Refresh after making changes.
      </MessageBarBody></MessageBar>
      {data.loading && <Spinner label={dataReady ? 'Loading accessible maintenance records across all pages' : 'Waiting for the Dataverse data API'} />}
      {!data.loading && !snapshot && <Text>Overview unavailable. No totals are shown because the read did not complete.</Text>}
      <section className={styles.metrics} aria-label="Accessible record counts" aria-busy={data.loading}>
        <Metric label="Equipment needing attention" count={snapshot ? equipment.length : undefined} complete={!!snapshot?.equipment.complete} loading={data.loading} />
        <Metric label="Accessible open requests" count={snapshot ? openRequests.length : undefined} complete={!!snapshot?.requests.complete} loading={data.loading} />
        <Metric label="Accessible overdue requests" count={snapshot ? overdueRequests.length : undefined} complete={!!snapshot?.requests.complete} loading={data.loading} />
        <Metric label="Accessible open work orders" count={snapshot ? openWorkOrders.length : undefined} complete={!!snapshot?.workOrders.complete} loading={data.loading} />
        <Metric label="Accessible overdue work orders" count={snapshot ? overdueWorkOrders.length : undefined} complete={!!snapshot?.workOrders.complete} loading={data.loading} />
      </section>
      {snapshot && <>
        <Text size={200} className={styles.muted}>
          Read completed {new Date(snapshot.loadedAt).toLocaleString()}. Counts are not organization-wide totals.
          All pages are followed up to 100 pages per table; incomplete reads are labelled.
          Reads are not a transactional snapshot. Search, filters and list pagination do not change the summary counts.
        </Text>
        <RecordList title="Overdue requests" rows={overdueRequests} complete={snapshot.requests.complete} reason={snapshot.requests.reason} onOpen={openRecord} />
        <RecordList title="Overdue work orders" rows={overdueWorkOrders} complete={snapshot.workOrders.complete} reason={snapshot.workOrders.reason} workOrders onOpen={openRecord} />
        <RecordList title="Equipment needing maintenance or out of service" rows={equipment} complete={snapshot.equipment.complete} reason={snapshot.equipment.reason} equipment onOpen={openRecord} />
      </>}
    </main>
  );
}

const GeneratedComponent = (props: GeneratedComponentProps) => (
  <PageErrorBoundary>
    <PageBody {...props} />
  </PageErrorBoundary>
);

export default GeneratedComponent;
