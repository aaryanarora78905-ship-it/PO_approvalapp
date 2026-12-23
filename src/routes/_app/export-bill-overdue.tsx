import { useEffect, useMemo, useRef, useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import { Download, FileText, Loader2, RefreshCw, Search } from "lucide-react";
import { toast } from "sonner";
import {
  DEFAULT_EXPORT_GROUP,
  DEFAULT_PAGE_SIZE,
  PAGE_SIZES,
  downloadExportBillAgingPdf,
  downloadExportBillOverdueExcel,
  downloadExportBillOverduePdf,
  formatBillAmount,
  formatDisplayDate,
  formatForeignAmount,
  formatPeriod,
  financialYearStartIso,
  getExportBillAging,
  getExportBillOverdue,
  getExportBillOverdueCompanies,
  getExportBillOverdueGroups,
  isAllCompanies,
  isCompanyGroup,
  isInrCurrency,
  type ExportBillOverdueItem,
  type ExportCompanyOption,
  type ExportOverdueView,
} from "@/lib/export-bill-overdue-api";
import { ExportAgingReportView } from "@/components/export/ExportAgingReport";
import { OnAccountOutstandingPanel } from "@/components/ledgers/OnAccountOutstandingPanel";
import { MultiSelect } from "@/components/MultiSelect";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";

export const Route = createFileRoute("/_app/export-bill-overdue")({
  validateSearch: (search: Record<string, unknown>): { view?: "aging" | "on-account" } => ({
    view: search.view === "on-account" ? "on-account" : undefined,
  }),
  head: () => ({ meta: [{ title: "Bill Overdue / Aging — PO Portal" }] }),
  component: ExportBillOverduePage,
});

function todayIso(): string {
  const d = new Date();
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, "0");
  const day = String(d.getDate()).padStart(2, "0");
  return `${y}-${m}-${day}`;
}

function AmountBlock({ row }: { row: ExportBillOverdueItem }) {
  return (
    <div className="tabular-nums">
      <div className="font-semibold">₹ {formatBillAmount(row.billAmount)}</div>
      {!isInrCurrency(row.billCurrency) && row.foreignAmount > 0 ? (
        <div className="text-[11px] text-muted-foreground">
          {formatForeignAmount(row.billCurrency, row.foreignAmount)}
        </div>
      ) : !isInrCurrency(row.billCurrency) ? (
        <div className="text-[11px] text-muted-foreground">{row.billCurrency}</div>
      ) : null}
    </div>
  );
}

function MobileBillCard({
  row,
  showCompany,
}: {
  row: ExportBillOverdueItem;
  showCompany: boolean;
}) {
  return (
    <article className="rounded-2xl border border-border bg-card p-3.5 shadow-soft">
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <h3 className="truncate text-sm font-semibold leading-snug">
            {row.customerName || row.ledgerName || "—"}
          </h3>
          <p className="mt-0.5 truncate text-xs text-muted-foreground">{row.billNo || "—"}</p>
          {showCompany && row.companyName ? (
            <p className="mt-0.5 truncate text-[11px] text-muted-foreground">{row.companyName}</p>
          ) : null}
        </div>
        <div className="shrink-0 text-right text-sm">
          <AmountBlock row={row} />
        </div>
      </div>
      <dl className="mt-3 grid grid-cols-2 gap-2 text-xs">
        <div>
          <dt className="text-muted-foreground">Bill date</dt>
          <dd className="mt-0.5 font-medium">{formatDisplayDate(row.billDate)}</dd>
        </div>
        <div className="text-right">
          <dt className="text-muted-foreground">Due date</dt>
          <dd className="mt-0.5 font-medium">{formatDisplayDate(row.dueDate)}</dd>
        </div>
      </dl>
    </article>
  );
}

function PaginationBar({
  from,
  to,
  totalCount,
  pageSize,
  setPageSize,
  safePage,
  totalPages,
  isFetching,
  onPrev,
  onNext,
}: {
  from: number;
  to: number;
  totalCount: number;
  pageSize: number;
  setPageSize: (n: (typeof PAGE_SIZES)[number]) => void;
  safePage: number;
  totalPages: number;
  isFetching: boolean;
  onPrev: () => void;
  onNext: () => void;
}) {
  return (
    <footer className="flex flex-col gap-2 border-t border-border px-2 py-2 sm:flex-row sm:items-center sm:justify-between sm:px-3">
      <p className="text-xs text-muted-foreground">
        {totalCount > 0 ? `Showing ${from} to ${to} of ${totalCount} entries` : "Loading page…"}
      </p>
      <div className="flex flex-wrap items-center gap-2">
        <Select
          value={String(pageSize)}
          onValueChange={(v) => setPageSize(Number(v) as (typeof PAGE_SIZES)[number])}
        >
          <SelectTrigger className="h-9 w-[88px] bg-background text-xs" aria-label="Rows per page">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            {PAGE_SIZES.map((size) => (
              <SelectItem key={size} value={String(size)}>
                {size}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="h-9 min-w-[4.5rem]"
          disabled={safePage <= 1 || isFetching || totalCount === 0}
          onClick={onPrev}
          aria-label="Previous page"
        >
          Prev
        </Button>
        <span className="px-1 text-xs tabular-nums text-muted-foreground">
          {totalCount === 0 ? "—" : `${safePage} / ${totalPages}`}
        </span>
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="h-9 min-w-[4.5rem]"
          disabled={safePage >= totalPages || isFetching || totalCount === 0}
          onClick={onNext}
          aria-label="Next page"
        >
          Next
        </Button>
      </div>
    </footer>
  );
}

function ExportBillOverduePage() {
  const routeSearch = Route.useSearch();
  const [sectionTab, setSectionTab] = useState<"aging" | "on-account">(() =>
    routeSearch.view === "on-account" ? "on-account" : "aging",
  );
  useEffect(() => {
    if (routeSearch.view === "on-account") {
      setSectionTab("on-account");
    }
  }, [routeSearch.view]);

  const queryClient = useQueryClient();
  const [companyValues, setCompanyValues] = useState<string[]>([]);
  const [groupValues, setGroupValues] = useState<string[]>([DEFAULT_EXPORT_GROUP]);
  const company = companyValues.length === 0 ? "All Companies" : companyValues.join(",");
  const groupName = groupValues.length === 0 ? DEFAULT_EXPORT_GROUP : groupValues.join("|");
  const [dateFromInput, setDateFromInput] = useState(() => financialYearStartIso(todayIso()));
  const [dateFrom, setDateFrom] = useState(() => financialYearStartIso(todayIso()));
  const [asOfInput, setAsOfInput] = useState(todayIso);
  const [asOf, setAsOf] = useState(todayIso);
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState<(typeof PAGE_SIZES)[number]>(DEFAULT_PAGE_SIZE);
  const [view, setView] = useState<ExportOverdueView>("overdue");
  /** Aging only: include Journal / JV lines up to To date (ERP Apply JV). */
  const [applyJv, setApplyJv] = useState(true);
  const [exporting, setExporting] = useState<"excel" | "pdf" | null>(null);
  const [refreshToken, setRefreshToken] = useState(0);
  const bypassCacheRef = useRef(false);

  const { data: companyPayload, isLoading: companiesLoading } = useQuery({
    queryKey: ["export-bill-overdue-companies"],
    queryFn: getExportBillOverdueCompanies,
    staleTime: 60 * 60_000,
  });

  const { data: groupList, isLoading: groupsLoading } = useQuery({
    queryKey: ["export-bill-overdue-groups"],
    queryFn: getExportBillOverdueGroups,
    staleTime: 60 * 60_000,
  });

  const companyOptions = useMemo<ExportCompanyOption[]>(
    () => (companyPayload?.options ?? []).filter((o) => o.value && o.label),
    [companyPayload],
  );
  const groupOptions = useMemo(
    () => companyOptions.filter((o) => o.kind === "group"),
    [companyOptions],
  );
  const factoryOptions = useMemo(
    () => companyOptions.filter((o) => o.kind === "company"),
    [companyOptions],
  );
  /** Company multi-select: groups first (enabled), then individual units. */
  const companyMultiOptions = useMemo(
    () => [
      ...groupOptions.map((o) => ({ value: o.value, label: o.label })),
      ...factoryOptions.map((o) => ({ value: o.value, label: o.label })),
    ],
    [groupOptions, factoryOptions],
  );
  const groups = useMemo(
    () => (groupList?.length ? groupList : [DEFAULT_EXPORT_GROUP]),
    [groupList],
  );
  const ledgerGroupOptions = useMemo(
    () => groups.map((g) => ({ value: g, label: g })),
    [groups],
  );
  const companyLabel = useMemo(() => {
    if (isAllCompanies(company)) return "All Companies";
    const labels = companyValues
      .map((v) => companyOptions.find((o) => o.value === v)?.label || v.replace(/^G-/i, ""))
      .filter(Boolean);
    if (labels.length === 0) return "All Companies";
    if (labels.length === 1) return labels[0];
    return `${labels.length} selected`;
  }, [company, companyValues, companyOptions]);
  const showCompanyColumn =
    isAllCompanies(company) || isCompanyGroup(company) || companyValues.length > 1;

  useEffect(() => {
    if (!companyPayload) return;
    if (companyValues.length === 0) return;
    const allowed = new Set(companyOptions.map((o) => o.value));
    const next = companyValues.filter((v) => allowed.has(v));
    if (next.length === companyValues.length) return;
    setCompanyValues(next);
    setPage(1);
  }, [companyPayload, companyOptions, companyValues]);

  useEffect(() => {
    if (!groupList?.length) return;
    const allowed = new Set(groupList.map((g) => g.toLowerCase()));
    const next = groupValues.filter((g) => allowed.has(g.toLowerCase()));
    if (next.length === groupValues.length && next.length > 0) return;
    if (next.length > 0) {
      setGroupValues(next);
    } else {
      const preferred =
        groupList.find((g) => g.toLowerCase() === DEFAULT_EXPORT_GROUP.toLowerCase()) ||
        groupList[0];
      setGroupValues([preferred]);
    }
    setPage(1);
  }, [groupList, groupValues]);

  // Debounce From / To so calendar changes don't spam ERP.
  useEffect(() => {
    const t = window.setTimeout(() => {
      let nextFrom = dateFromInput;
      let nextTo = asOfInput;
      if (nextFrom && nextTo && nextFrom > nextTo) nextFrom = nextTo;
      setDateFrom((prev) => {
        if (prev === nextFrom) return prev;
        setPage(1);
        return nextFrom;
      });
      setAsOf((prev) => {
        if (prev === nextTo) return prev;
        setPage(1);
        return nextTo;
      });
    }, 350);
    return () => window.clearTimeout(t);
  }, [dateFromInput, asOfInput]);

  useEffect(() => {
    const t = window.setTimeout(() => {
      const next = searchInput.trim();
      setSearch((prev) => {
        if (prev === next) return prev;
        setPage(1);
        return next;
      });
    }, 300);
    return () => window.clearTimeout(t);
  }, [searchInput]);

  const filtersReady = Boolean(company && groupName && dateFrom && asOf);

  const overdueQuery = useQuery({
    queryKey: ["export-bill-overdue", "erp-v3", company, groupName, dateFrom, asOf, search, page, pageSize, refreshToken],
    queryFn: async () => {
      const refresh = bypassCacheRef.current;
      const data = await getExportBillOverdue({
        company,
        groupName,
        dateFrom,
        asOf,
        search,
        page,
        pageSize,
        refresh,
      });
      bypassCacheRef.current = false;
      return data;
    },
    // Load the active view first so the UI paints sooner; the other view reuses the warm cache.
    enabled: filtersReady && view === "overdue",
    staleTime: 60 * 60_000,
    gcTime: 4 * 60 * 60_000,
    retry: 1,
    placeholderData: keepPreviousData,
    refetchOnWindowFocus: false,
  });

  const agingQuery = useQuery({
    queryKey: [
      "export-bill-aging",
      "erp-v12-apply-jv",
      company,
      groupName,
      dateFrom,
      asOf,
      applyJv,
      refreshToken,
    ],
    queryFn: async () => {
      const refresh = bypassCacheRef.current;
      const data = await getExportBillAging({
        company,
        groupName,
        dateFrom,
        asOf,
        applyJv,
        refresh,
      });
      bypassCacheRef.current = false;
      return data;
    },
    enabled: filtersReady && view === "aging",
    staleTime: 60 * 60_000,
    gcTime: 4 * 60 * 60_000,
    retry: 1,
    placeholderData: keepPreviousData,
    refetchOnWindowFocus: false,
  });

  // After the active report lands, warm the other tab in the background (same SQL universe).
  useEffect(() => {
    if (!filtersReady) return;
    if (view === "overdue" && !overdueQuery.data) return;
    if (view === "aging" && !agingQuery.data) return;
    const idle = window.setTimeout(() => {
      if (view === "overdue") {
        void queryClient.prefetchQuery({
          queryKey: [
            "export-bill-aging",
            "erp-v12-apply-jv",
            company,
            groupName,
            dateFrom,
            asOf,
            applyJv,
            refreshToken,
          ],
          queryFn: () =>
            getExportBillAging({ company, groupName, dateFrom, asOf, applyJv }),
          staleTime: 60 * 60_000,
        });
      } else {
        void queryClient.prefetchQuery({
          queryKey: [
            "export-bill-overdue",
            "erp-v3",
            company,
            groupName,
            dateFrom,
            asOf,
            search,
            page,
            pageSize,
            refreshToken,
          ],
          queryFn: () =>
            getExportBillOverdue({
              company,
              groupName,
              dateFrom,
              asOf,
              search,
              page,
              pageSize,
            }),
          staleTime: 60 * 60_000,
        });
      }
    }, 50);
    return () => window.clearTimeout(idle);
  }, [
    filtersReady,
    view,
    overdueQuery.data,
    agingQuery.data,
    company,
    groupName,
    dateFrom,
    asOf,
    applyJv,
    search,
    page,
    pageSize,
    refreshToken,
    queryClient,
  ]);

  const items = overdueQuery.data?.items ?? [];
  const totalCount = overdueQuery.data?.totalCount ?? 0;
  const totalPages = Math.max(1, overdueQuery.data?.totalPages || 1);
  const safePage = Math.min(page, totalPages);
  const from = totalCount === 0 ? 0 : (safePage - 1) * pageSize + 1;
  const to = Math.min(safePage * pageSize, totalCount);
  const showSkeleton = overdueQuery.isFetching && items.length === 0;
  const isUpdating = overdueQuery.isFetching && items.length > 0;
  const isInitialLoad = overdueQuery.isFetching && !overdueQuery.isFetched;

  // Prefetch next page from API cache (usually instant after first load).
  useEffect(() => {
    if (!filtersReady || view !== "overdue" || !overdueQuery.isSuccess) return;
    if (safePage >= totalPages) return;
    void queryClient.prefetchQuery({
      queryKey: ["export-bill-overdue", "erp-v3", company, groupName, dateFrom, asOf, search, safePage + 1, pageSize],
      queryFn: () =>
        getExportBillOverdue({
          company,
          groupName,
          dateFrom,
          asOf,
          search,
          page: safePage + 1,
          pageSize,
        }),
      staleTime: 60 * 60_000,
    });
  }, [
    filtersReady,
    view,
    overdueQuery.isSuccess,
    safePage,
    totalPages,
    company,
    groupName,
    dateFrom,
    asOf,
    search,
    pageSize,
    queryClient,
  ]);

  const emptyMessage = filtersReady
    ? search
      ? `No overdue bills match “${search}”`
      : "No overdue bills for this filter"
    : "Loading filters…";

  const canExport =
    filtersReady &&
    (view === "aging" ? (agingQuery.data?.totalBills ?? 0) > 0 : totalCount > 0);

  async function exportExcel() {
    if (!canExport) {
      toast.error("Nothing to export");
      return;
    }
    setExporting("excel");
    try {
      await downloadExportBillOverdueExcel({ company, dateFrom, asOf, groupName });
      toast.success(view === "aging" ? "Excel downloaded (Overdue + Aging sheets)" : "Excel downloaded");
    } catch (err: unknown) {
      toast.error(err instanceof Error ? err.message : "Export failed");
    } finally {
      setExporting(null);
    }
  }

  async function exportPdf() {
    if (!canExport) {
      toast.error("Nothing to export");
      return;
    }
    setExporting("pdf");
    try {
      if (view === "aging") {
        await downloadExportBillAgingPdf({ company, dateFrom, asOf, groupName, applyJv });
        toast.success("Aging PDF downloaded");
      } else {
        await downloadExportBillOverduePdf({ company, dateFrom, asOf, groupName });
        toast.success("Overdue PDF downloaded");
      }
    } catch (err: unknown) {
      toast.error(err instanceof Error ? err.message : "PDF export failed");
    } finally {
      setExporting(null);
    }
  }

  const exportButton = (
    <div className="flex flex-wrap items-center gap-2">
      <Button
        type="button"
        variant="outline"
        size="sm"
        className="h-9 shrink-0 gap-1.5"
        disabled={overdueQuery.isFetching || agingQuery.isFetching || !filtersReady}
        onClick={() => {
          bypassCacheRef.current = true;
          setRefreshToken((n) => n + 1);
        }}
        aria-label="Refresh overdue bills"
      >
        <RefreshCw className={`h-4 w-4 ${overdueQuery.isFetching ? "animate-spin" : ""}`} />
        Refresh
      </Button>
      <Button
        type="button"
        variant="outline"
        size="sm"
        className="h-9 shrink-0 gap-1.5"
        disabled={Boolean(exporting) || !canExport || overdueQuery.isFetching || agingQuery.isFetching}
        onClick={() => void exportExcel()}
        aria-label="Export to Excel"
      >
        {exporting === "excel" ? <Loader2 className="h-4 w-4 animate-spin" /> : <Download className="h-4 w-4" />}
        Export Excel
      </Button>
      <Button
        type="button"
        variant="outline"
        size="sm"
        className="h-9 shrink-0 gap-1.5"
        disabled={Boolean(exporting) || !canExport || overdueQuery.isFetching || agingQuery.isFetching}
        onClick={() => void exportPdf()}
        aria-label="Export to PDF"
      >
        {exporting === "pdf" ? <Loader2 className="h-4 w-4 animate-spin" /> : <FileText className="h-4 w-4" />}
        Export PDF
      </Button>
    </div>
  );

  const pagination = (totalCount > 0 || (overdueQuery.isFetching && filtersReady)) && (
    <PaginationBar
      from={from}
      to={to}
      totalCount={totalCount}
      pageSize={pageSize}
      setPageSize={(n) => {
        setPageSize(n);
        setPage(1);
      }}
      safePage={safePage}
      totalPages={totalPages}
      isFetching={overdueQuery.isFetching}
      onPrev={() => setPage((p) => Math.max(1, p - 1))}
      onNext={() => setPage((p) => Math.min(totalPages, p + 1))}
    />
  );

  return (
    <div className="export-report-fit @container flex min-h-0 min-w-0 flex-1 flex-col gap-2 overflow-hidden pb-0">
      <div className="flex shrink-0 flex-wrap items-center justify-between gap-2 rounded-2xl border border-border bg-card px-3 py-2 shadow-soft">
        <div
          className="inline-flex rounded-lg border border-border bg-muted/40 p-0.5"
          role="tablist"
          aria-label="Bill Overdue Aging sections"
        >
          {(
            [
              { id: "aging", label: "Bill Overdue Aging" },
              { id: "on-account", label: "On-Account Outstanding (FIFO)" },
            ] as const
          ).map((tab) => (
            <button
              key={tab.id}
              type="button"
              role="tab"
              aria-selected={sectionTab === tab.id}
              onClick={() => setSectionTab(tab.id)}
              className={cn(
                "whitespace-nowrap rounded-md px-3 py-1.5 text-xs font-medium transition-colors sm:text-sm",
                sectionTab === tab.id
                  ? "bg-primary text-primary-foreground shadow-sm"
                  : "text-muted-foreground hover:bg-secondary hover:text-foreground",
              )}
            >
              {tab.label}
            </button>
          ))}
        </div>
      </div>

      {sectionTab === "on-account" ? (
        <OnAccountOutstandingPanel />
      ) : (
        <>
      <div className="relative z-20 flex shrink-0 flex-col gap-2 rounded-2xl border border-border bg-card p-2.5 shadow-soft sm:p-3">
        <div className="flex flex-col gap-2 @[40rem]:flex-row @[40rem]:items-center @[40rem]:justify-between">
          <h1 className="text-[clamp(1.05rem,2.6cqi,1.4rem)] font-semibold tracking-tight">
            Bill Overdue / Aging
          </h1>
          {exportButton}
        </div>
        <section
          className="grid grid-cols-1 gap-2 @[28rem]:grid-cols-2 @[56rem]:grid-cols-3 @[80rem]:grid-cols-[minmax(0,1.3fr)_minmax(0,1.1fr)_minmax(9rem,11rem)_minmax(9rem,11rem)_minmax(12rem,auto)]"
          aria-label="Bill overdue and aging filters"
        >
          <div className="min-w-0 space-y-1">
            <Label className="text-xs">Company</Label>
            <MultiSelect
              options={companyMultiOptions}
              values={companyValues}
              onChange={(next) => {
                setCompanyValues(next);
                setPage(1);
              }}
              placeholder={companiesLoading ? "Loading…" : "All companies / groups"}
              disabled={companiesLoading}
              searchPlaceholder="Search company or group…"
              selectAllLabel="All companies / groups"
              emptyText={
                groupOptions.length === 0
                  ? "No companies loaded"
                  : "No match — try another name"
              }
            />
            <p className="text-[10px] text-muted-foreground">
              Groups and individual companies are both selectable
              {groupOptions.length > 0 ? ` (${groupOptions.length} groups)` : ""}.
            </p>
          </div>
          <div className="min-w-0 space-y-1">
            <Label className="text-xs">Group Name</Label>
            <MultiSelect
              options={ledgerGroupOptions}
              values={groupValues}
              onChange={(next) => {
                setGroupValues(next.length > 0 ? next : [DEFAULT_EXPORT_GROUP]);
                setPage(1);
              }}
              placeholder={groupsLoading ? "Loading…" : "Select debtor / creditor groups"}
              disabled={groupsLoading}
              searchPlaceholder="Search Domestic, Overseas, Services…"
              selectAllLabel="All ledger groups"
              emptyText="No ledger groups loaded"
            />
            <p className="text-[10px] text-muted-foreground">
              Select multiple (e.g. Domestic + Overseas) to view them together.
            </p>
          </div>
          <div className="min-w-0 space-y-1">
            <Label htmlFor="export-from" className="text-xs">From date</Label>
            <Input
              id="export-from"
              type="date"
              value={dateFromInput}
              max={asOfInput}
              onChange={(e) => setDateFromInput(e.target.value)}
              className="h-9 bg-background text-sm"
            />
          </div>
          <div className="min-w-0 space-y-1">
            <Label htmlFor="export-asof" className="text-xs">To date</Label>
            <Input
              id="export-asof"
              type="date"
              value={asOfInput}
              onChange={(e) => setAsOfInput(e.target.value)}
              className="h-9 bg-background text-sm"
            />
          </div>
          <fieldset className="min-w-0 space-y-1">
            <legend className="text-xs font-medium leading-none">Report</legend>
            <div
              className="flex h-9 rounded-md border border-border p-0.5"
              role="radiogroup"
              aria-label="Overdue bills or aging report"
            >
              {(
                [
                  { id: "overdue", label: "Overdue bills" },
                  { id: "aging", label: "Aging report" },
                ] as const
              ).map((opt) => (
                <button
                  key={opt.id}
                  type="button"
                  role="radio"
                  aria-checked={view === opt.id}
                  onClick={() => setView(opt.id)}
                  className={cn(
                    "flex-1 whitespace-nowrap rounded-sm px-2 text-[0.95em] font-medium transition-colors",
                    view === opt.id
                      ? "bg-primary text-primary-foreground"
                      : "text-muted-foreground hover:bg-secondary hover:text-foreground",
                  )}
                >
                  {opt.label}
                </button>
              ))}
            </div>
          </fieldset>
          {view === "aging" ? (
            <div className="min-w-0 space-y-1">
              <Label className="text-xs">Apply JV</Label>
              <Button
                type="button"
                variant={applyJv ? "default" : "outline"}
                className="h-9 w-full justify-center text-xs sm:text-sm"
                aria-pressed={applyJv}
                title={
                  applyJv
                    ? "Journal / JV lines up to To date are included"
                    : "Journal / JV lines are excluded from aging"
                }
                onClick={() => setApplyJv((v) => !v)}
              >
                {applyJv ? "Apply JV · On" : "Apply JV · Off"}
              </Button>
              <p className="text-[10px] text-muted-foreground">
                On = include Journal / JV as of To date (ERP-style).
              </p>
            </div>
          ) : null}
        </section>
        <div className="relative">
          <Search className="pointer-events-none absolute left-2.5 top-1/2 h-3.5 w-3.5 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
            placeholder="Search company, customer, bill no, date, amount…"
            className="h-9 bg-background pl-8 text-sm"
            aria-label="Search overdue bills and aging report"
          />
        </div>
        {(companiesLoading || groupsLoading) && (
          <p className="text-xs text-muted-foreground">Loading filters…</p>
        )}
      </div>

      {view === "overdue" && (showSkeleton || isUpdating) && (
        <div className="flex shrink-0 items-center gap-2 text-xs text-muted-foreground" aria-live="polite">
          <Loader2 className="h-3.5 w-3.5 animate-spin" aria-hidden />
          {showSkeleton
            ? isInitialLoad
              ? `Loading ${companyLabel}…`
              : "Updating…"
            : "Updating… previous rows stay visible."}
        </div>
      )}
      {view === "overdue" && overdueQuery.isError && (
        <p className="shrink-0 text-xs text-destructive" role="alert">
          Failed to load overdue bills. Please try again.
        </p>
      )}

      {view === "aging" && agingQuery.isFetching && agingQuery.data && (
        <div className="flex shrink-0 items-center gap-2 text-xs text-muted-foreground" aria-live="polite">
          <Loader2 className="h-3.5 w-3.5 animate-spin" aria-hidden />
          Updating aging report…
        </div>
      )}
      {view === "aging" && agingQuery.isError && (
        <p className="shrink-0 text-xs text-destructive" role="alert">
          Failed to load aging report. Please try again.
        </p>
      )}

      {view === "aging" ? (
        <ExportAgingReportView
          report={agingQuery.data}
          loading={agingQuery.isFetching && !agingQuery.data}
          showCompany={showCompanyColumn}
          companyLabel={companyLabel}
          search={search}
        />
      ) : (
        <div className="flex min-h-0 min-w-0 flex-1 flex-col overflow-hidden">
      <section className="flex min-h-0 min-w-0 flex-1 flex-col overflow-hidden @[56rem]:hidden" aria-label="Overdue bills compact">
        <header className="mb-2 shrink-0 px-0.5">
          <h2 className="text-sm font-semibold">Overdue bills</h2>
          <p className="text-[11px] text-muted-foreground">
            {filtersReady
              ? `${companyLabel} · Group: ${overdueQuery.data?.groupName || groupName}${
                  overdueQuery.data
                    ? ` · ${totalCount} bill(s) · ${formatPeriod(overdueQuery.data.dateFrom || dateFrom, overdueQuery.data.asOf)}`
                    : ""
                }`
              : "Preparing…"}
          </p>
        </header>

        {showSkeleton ? (
          <div className="grid gap-3">
            {Array.from({ length: 6 }).map((_, i) => (
              <div
                key={`sk-m-${i}`}
                className="h-[5.5rem] animate-pulse rounded-xl border border-border bg-muted/60"
              />
            ))}
          </div>
        ) : !overdueQuery.isFetching && items.length === 0 ? (
          <div className="rounded-2xl border border-dashed border-border bg-card px-4 py-10 text-center text-sm text-muted-foreground">
            {emptyMessage}
          </div>
        ) : (
          <div className="min-h-0 flex-1 space-y-3 overflow-y-auto">
            {items.map((row, i) => (
              <MobileBillCard
                key={`${row.companyName}-${row.customerName}-${row.billNo}-${i}`}
                row={row}
                showCompany={showCompanyColumn}
              />
            ))}
          </div>
        )}

        {pagination ? (
          <div className="mt-2 shrink-0 overflow-hidden rounded-2xl border border-border bg-card shadow-soft">
            {pagination}
          </div>
        ) : null}
      </section>

      <section className="hidden min-h-0 min-w-0 flex-1 flex-col overflow-hidden rounded-2xl border border-border bg-card shadow-soft @[56rem]:flex">
        <header className="flex shrink-0 flex-wrap items-center justify-between gap-2 border-b border-border px-4 py-2">
          <div>
            <h2 className="text-sm font-semibold">Overdue bills</h2>
            <p className="text-[11px] text-muted-foreground">
              {filtersReady
                ? `${companyLabel} · Group: ${overdueQuery.data?.groupName || groupName} · ${
                    overdueQuery.data
                      ? `${totalCount} bill(s) · ${formatPeriod(overdueQuery.data.dateFrom || dateFrom, overdueQuery.data.asOf)}`
                      : "loading…"
                  }`
                : "Preparing…"}
            </p>
          </div>
        </header>
        <div className="min-h-0 min-w-0 flex-1 overflow-auto">
          <table className="w-full table-auto border-separate border-spacing-0 caption-bottom">
            <TableHeader>
              <TableRow className="hover:bg-transparent">
                {showCompanyColumn ? (
                  <TableHead className="sticky top-0 z-20 border-b border-border bg-card">Company</TableHead>
                ) : null}
                <TableHead className="sticky top-0 z-20 border-b border-border bg-card">Customer name</TableHead>
                <TableHead className="sticky top-0 z-20 border-b border-border bg-card">Bill no</TableHead>
                <TableHead className="sticky top-0 z-20 border-b border-border bg-card">Bill date</TableHead>
                <TableHead className="sticky top-0 z-20 border-b border-border bg-card text-right">Amount</TableHead>
                <TableHead className="sticky top-0 z-20 border-b border-border bg-card">Due date</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {showSkeleton ? (
                Array.from({ length: 8 }).map((_, i) => (
                  <TableRow key={`sk-d-${i}`}>
                    <TableCell colSpan={showCompanyColumn ? 6 : 5} className="py-3">
                      <div className="h-4 w-full animate-pulse rounded bg-muted" />
                    </TableCell>
                  </TableRow>
                ))
              ) : !overdueQuery.isFetching && items.length === 0 ? (
                <TableRow>
                  <TableCell
                    colSpan={showCompanyColumn ? 6 : 5}
                    className="py-8 text-center text-sm text-muted-foreground"
                  >
                    {emptyMessage}
                  </TableCell>
                </TableRow>
              ) : (
                items.map((row, i) => (
                  <TableRow key={`${row.companyName}-${row.customerName}-${row.billNo}-${i}`}>
                    {showCompanyColumn ? (
                      <TableCell className="max-w-[28cqi] truncate">
                        {row.companyName || "—"}
                      </TableCell>
                    ) : null}
                    <TableCell className="max-w-[36cqi] truncate font-medium">
                      {row.customerName || row.ledgerName || "—"}
                    </TableCell>
                    <TableCell className="whitespace-nowrap">
                      {row.billNo || "—"}
                    </TableCell>
                    <TableCell className="whitespace-nowrap">
                      {formatDisplayDate(row.billDate)}
                    </TableCell>
                    <TableCell className="whitespace-nowrap text-right">
                      <AmountBlock row={row} />
                    </TableCell>
                    <TableCell className="whitespace-nowrap">
                      {formatDisplayDate(row.dueDate)}
                    </TableCell>
                  </TableRow>
                ))
              )}
            </TableBody>
          </table>
        </div>
        {pagination}
      </section>
        </div>
      )}
        </>
      )}
    </div>
  );
}
