import { useEffect, useMemo, useRef, useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Download, Loader2, RefreshCw, Search } from "lucide-react";
import { toast } from "sonner";
import {
  downloadOnAccountCsv,
  filterOnAccountRows,
  formatInrAbs,
  getDrCrSide,
  getOnAccountCompanies,
  getOnAccountOutstanding,
  onAccountGroupNames,
  summarizeOnAccountRows,
  type OnAccountCategoryFilter,
  type OnAccountOutstandingRow,
} from "@/lib/on-account-outstanding-api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import {
  Select,
  SelectContent,
  SelectGroup,
  SelectItem,
  SelectLabel,
  SelectSeparator,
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

const ALL_COMPANIES_VALUE = "all";
const GROUP_VALUE_PREFIX = "group:";

function todayIso(): string {
  const d = new Date();
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, "0");
  const day = String(d.getDate()).padStart(2, "0");
  return `${y}-${m}-${day}`;
}

function formatUpdatedTime(iso: string | undefined): string | null {
  if (!iso) return null;
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return null;
  return d.toLocaleTimeString("en-IN", { hour: "2-digit", minute: "2-digit", hour12: false });
}

function DrCrAmount({
  amount,
  className,
}: {
  amount: number;
  className?: string;
}) {
  const side = getDrCrSide(amount);
  return (
    <span className={cn("inline-flex items-center justify-end gap-1.5 tabular-nums", className)}>
      <span className="font-semibold">{formatInrAbs(amount)}</span>
      {side ? (
        <span
          className={cn(
            "rounded px-1.5 py-0.5 text-[10px] font-semibold leading-none",
            side === "Dr"
              ? "bg-amber-500/15 text-amber-700 dark:text-amber-300"
              : "bg-emerald-500/15 text-emerald-700 dark:text-emerald-300",
          )}
        >
          {side}
        </span>
      ) : null}
    </span>
  );
}

function KpiCard({
  label,
  value,
  sublabel,
}: {
  label: string;
  value: React.ReactNode;
  sublabel?: string;
}) {
  return (
    <div className="rounded-xl border border-border bg-card px-3.5 py-2.5 shadow-soft">
      <div className="text-[11px] font-medium text-muted-foreground">{label}</div>
      <div className="mt-1 text-base font-semibold tracking-tight">{value}</div>
      {sublabel ? (
        <div className="mt-0.5 text-[11px] text-muted-foreground">{sublabel}</div>
      ) : null}
    </div>
  );
}

function MobileOnAccountCard({ row }: { row: OnAccountOutstandingRow }) {
  return (
    <article className="rounded-2xl border border-border bg-card p-3.5 shadow-soft">
      <div className="flex items-start justify-between gap-2">
        <div className="min-w-0">
          <h3 className="truncate text-sm font-semibold leading-snug">{row.ledgerName}</h3>
          <p className="mt-0.5 truncate text-[11px] text-muted-foreground">
            {[row.under, row.category].filter(Boolean).join(" · ") || row.companyName}
          </p>
          <p className="mt-0.5 truncate text-[11px] text-muted-foreground">{row.companyName}</p>
        </div>
        <span className="shrink-0 rounded-full bg-secondary px-2 py-0.5 text-[10px] font-medium text-secondary-foreground">
          {row.openBillsAfterFifo} / {row.openBillsBeforeFifo} bills open
        </span>
      </div>

      <dl className="mt-3 grid grid-cols-1 gap-2 border-t border-border/60 pt-2.5 text-xs">
        <div className="flex items-center justify-between gap-2">
          <dt className="text-muted-foreground">On Account Sum</dt>
          <dd>
            <DrCrAmount amount={row.onAccountSum} />
          </dd>
        </div>
        <div className="flex items-center justify-between gap-2">
          <dt className="text-muted-foreground">Ledger Outstanding Sum</dt>
          <dd>
            <DrCrAmount amount={row.ledgerOutstandingSum} />
          </dd>
        </div>
        <div className="flex items-center justify-between gap-2">
          <dt className="text-muted-foreground">Auto FIFO Bill O/S</dt>
          <dd>
            <DrCrAmount amount={row.autoFifoBillOutstanding} />
          </dd>
        </div>
      </dl>
    </article>
  );
}

export function OnAccountOutstandingPanel() {
  const [companySelection, setCompanySelection] = useState<string | null>(null);
  const [asOnDateInput, setAsOnDateInput] = useState(todayIso);
  const [asOnDate, setAsOnDate] = useState(todayIso);
  const [category, setCategory] = useState<OnAccountCategoryFilter>("all");
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [onlyWithOnAccount, setOnlyWithOnAccount] = useState(true);
  const [excludeInterCompany, setExcludeInterCompany] = useState(true);

  const companiesQuery = useQuery({
    queryKey: ["on-account-outstanding-companies"],
    queryFn: getOnAccountCompanies,
    staleTime: 60 * 60_000,
  });

  useEffect(() => {
    if (companySelection === null && companiesQuery.data && companiesQuery.data.length > 0) {
      setCompanySelection(String(companiesQuery.data[0].id));
    }
  }, [companySelection, companiesQuery.data]);

  const groupNames = useMemo(() => onAccountGroupNames(companiesQuery.data ?? []), [companiesQuery.data]);
  const isAllCompanies = companySelection === ALL_COMPANIES_VALUE;
  const group = companySelection?.startsWith(GROUP_VALUE_PREFIX)
    ? companySelection.slice(GROUP_VALUE_PREFIX.length)
    : null;
  const companyId =
    companySelection === null || isAllCompanies || group !== null ? null : Number(companySelection);

  useEffect(() => {
    const t = window.setTimeout(() => setAsOnDate(asOnDateInput), 300);
    return () => window.clearTimeout(t);
  }, [asOnDateInput]);

  useEffect(() => {
    const t = window.setTimeout(() => setSearch(searchInput.trim()), 300);
    return () => window.clearTimeout(t);
  }, [searchInput]);

  const forceRefreshRef = useRef(false);

  // Only company / as-on date / intercompany hit the API; category, search and
  // "only with on-account" are applied to the loaded rows below.
  const reportQuery = useQuery({
    queryKey: ["on-account-outstanding", companySelection, asOnDate, excludeInterCompany],
    queryFn: () => {
      const refresh = forceRefreshRef.current;
      forceRefreshRef.current = false;
      return getOnAccountOutstanding({
        companyId,
        group,
        asOnDate,
        category: "all",
        excludeInterCompany,
        onlyWithOnAccount: false,
        refresh,
      });
    },
    enabled: companySelection !== null && Boolean(asOnDate),
    staleTime: 5 * 60_000,
    placeholderData: keepPreviousData,
    refetchOnWindowFocus: false,
  });

  const rows = useMemo(
    () =>
      filterOnAccountRows(reportQuery.data?.rows ?? [], {
        category,
        search,
        onlyWithOnAccount,
      }),
    [reportQuery.data, category, search, onlyWithOnAccount],
  );
  const summary = useMemo(
    () => (reportQuery.data ? summarizeOnAccountRows(rows) : undefined),
    [reportQuery.data, rows],
  );
  const isInitialLoad = reportQuery.isLoading && !reportQuery.data;
  const isShowingStaleData = reportQuery.isFetching && reportQuery.isPlaceholderData;
  const updatedAt = formatUpdatedTime(reportQuery.data?.generatedAt);

  function handleRefresh() {
    forceRefreshRef.current = true;
    void reportQuery.refetch();
  }

  function handleExportCsv() {
    if (!reportQuery.data || rows.length === 0) {
      toast.error("Nothing to export");
      return;
    }
    downloadOnAccountCsv({ ...reportQuery.data, rows, summary: summary ?? reportQuery.data.summary });
    toast.success("CSV downloaded");
  }

  return (
    <div className="flex min-h-0 min-w-0 flex-1 flex-col gap-2.5 overflow-hidden">
      {/* Filters */}
      <div className="flex shrink-0 flex-col gap-2.5 rounded-2xl border border-border bg-card p-3 shadow-soft">
        <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2 lg:grid-cols-[minmax(0,1.4fr)_minmax(9rem,11rem)_minmax(8rem,10rem)_minmax(0,1.2fr)_auto]">
          <div className="min-w-0 space-y-1">
            <Label htmlFor="on-account-company" className="text-xs">
              Company
            </Label>
            <Select
              value={companySelection ?? ""}
              onValueChange={setCompanySelection}
              disabled={companiesQuery.isLoading}
            >
              <SelectTrigger id="on-account-company" className="h-9 bg-background text-sm">
                <SelectValue placeholder="Select company…" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value={ALL_COMPANIES_VALUE} className="font-medium">
                  All Companies
                </SelectItem>
                {groupNames.length > 0 ? (
                  <>
                    <SelectSeparator />
                    <SelectGroup>
                      <SelectLabel className="text-[11px] text-muted-foreground">Group company (all units)</SelectLabel>
                      {groupNames.map((name) => (
                        <SelectItem key={`group-${name}`} value={`${GROUP_VALUE_PREFIX}${name}`}>
                          {name} (Group)
                        </SelectItem>
                      ))}
                    </SelectGroup>
                    <SelectSeparator />
                  </>
                ) : null}
                <SelectGroup>
                  {groupNames.length > 0 ? (
                    <SelectLabel className="text-[11px] text-muted-foreground">Company</SelectLabel>
                  ) : null}
                  {(companiesQuery.data ?? []).map((c) => (
                    <SelectItem key={c.id} value={String(c.id)}>
                      {c.name}
                    </SelectItem>
                  ))}
                </SelectGroup>
              </SelectContent>
            </Select>
          </div>

          <div className="min-w-0 space-y-1">
            <Label htmlFor="on-account-as-on" className="text-xs">
              As-On Date
            </Label>
            <Input
              id="on-account-as-on"
              type="date"
              value={asOnDateInput}
              onChange={(e) => setAsOnDateInput(e.target.value)}
              className="h-9 bg-background text-sm"
            />
          </div>

          <div className="min-w-0 space-y-1">
            <Label htmlFor="on-account-category" className="text-xs">
              Category
            </Label>
            <Select
              value={category}
              onValueChange={(v) => setCategory(v as OnAccountCategoryFilter)}
            >
              <SelectTrigger id="on-account-category" className="h-9 bg-background text-sm">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All</SelectItem>
                <SelectItem value="customer">Customer / Debtors</SelectItem>
                <SelectItem value="supplier">Supplier / Creditors</SelectItem>
              </SelectContent>
            </Select>
          </div>

          <div className="min-w-0 space-y-1">
            <Label htmlFor="on-account-search" className="text-xs">
              Search Ledger
            </Label>
            <div className="relative">
              <Search className="pointer-events-none absolute left-2.5 top-1/2 h-3.5 w-3.5 -translate-y-1/2 text-muted-foreground" />
              <Input
                id="on-account-search"
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
                placeholder="Ledger name or group…"
                className="h-9 bg-background pl-8 text-sm"
              />
            </div>
          </div>

          <div className="flex items-end gap-2">
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="h-9 gap-1.5"
              disabled={reportQuery.isFetching || companySelection === null}
              onClick={handleRefresh}
              title="Recalculate from the ERP (bypasses the 10-minute cache)"
            >
              <RefreshCw className={cn("h-4 w-4", reportQuery.isFetching && "animate-spin")} />
              Refresh
            </Button>
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="h-9 gap-1.5"
              disabled={rows.length === 0 || reportQuery.isFetching}
              onClick={handleExportCsv}
            >
              <Download className="h-4 w-4" />
              Export CSV
            </Button>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-x-6 gap-y-2 border-t border-border/60 pt-2">
          <label className="flex cursor-pointer items-center gap-2 text-xs font-medium">
            <Switch
              checked={onlyWithOnAccount}
              onCheckedChange={setOnlyWithOnAccount}
              aria-label="Only with On-Account"
            />
            <span>Only with On-Account</span>
          </label>
          <label className="flex cursor-pointer items-center gap-2 text-xs font-medium">
            <Switch
              checked={excludeInterCompany}
              onCheckedChange={setExcludeInterCompany}
              aria-label="Exclude Intercompany"
            />
            <span>Exclude Intercompany</span>
          </label>
          {reportQuery.isFetching ? (
            <span className="ml-auto inline-flex items-center gap-1.5 text-xs text-muted-foreground">
              <Loader2 className="h-3.5 w-3.5 animate-spin" />
              {isAllCompanies || group !== null
                ? "Calculating Auto FIFO across all companies… first load can take up to a minute"
                : "Calculating Auto FIFO…"}
            </span>
          ) : updatedAt ? (
            <span className="ml-auto text-xs text-muted-foreground">
              Updated {updatedAt}
              {reportQuery.data?.fromCache ? " (cached)" : ""}
            </span>
          ) : null}
        </div>
      </div>

      {/* KPI Summary Cards */}
      <div className="grid shrink-0 grid-cols-2 gap-2.5 lg:grid-cols-4">
        <KpiCard
          label="Total Ledgers"
          value={summary ? summary.totalLedgers.toLocaleString("en-IN") : "—"}
          sublabel={onlyWithOnAccount ? "With non-zero On-Account" : "All bill-wise ledgers"}
        />
        <KpiCard
          label="Total On-Account"
          value={summary ? <DrCrAmount amount={summary.totalOnAccountSum} /> : "—"}
          sublabel="Net unallocated on-account"
        />
        <KpiCard
          label="Total Ledger O/S"
          value={summary ? <DrCrAmount amount={summary.totalLedgerOutstandingSum} /> : "—"}
          sublabel="Per vw_LedgerSummary"
        />
        <KpiCard
          label="Total Auto FIFO Bill O/S"
          value={summary ? <DrCrAmount amount={summary.totalAutoFifoBillOutstanding} /> : "—"}
          sublabel="After oldest-first knock-off"
        />
      </div>

      {reportQuery.isError ? (
        <div className="rounded-xl border border-destructive/40 bg-destructive/10 px-3.5 py-2.5 text-xs text-destructive">
          {reportQuery.error instanceof Error
            ? reportQuery.error.message
            : "Failed to load On-Account Outstanding report."}
        </div>
      ) : null}

      {/* Mobile Cards */}
      <div
        className={cn(
          "flex-1 space-y-2 overflow-y-auto transition-opacity md:hidden",
          isShowingStaleData && "pointer-events-none opacity-50",
        )}
        aria-busy={reportQuery.isFetching}
      >
        {isInitialLoad ? (
          Array.from({ length: 5 }).map((_, i) => (
            <div key={i} className="h-28 animate-pulse rounded-2xl border border-border bg-card" />
          ))
        ) : rows.length === 0 ? (
          <div className="rounded-2xl border border-border bg-card p-6 text-center text-sm text-muted-foreground">
            No ledgers match the selected filters.
          </div>
        ) : (
          rows.map((row) => (
            <MobileOnAccountCard key={`${row.companyId}-${row.ledgerId}`} row={row} />
          ))
        )}
      </div>

      {/* Desktop Table */}
      <div
        className={cn(
          "hidden min-h-0 flex-1 overflow-auto rounded-2xl border border-border bg-card shadow-soft transition-opacity md:block",
          isShowingStaleData && "pointer-events-none opacity-50",
        )}
        aria-busy={reportQuery.isFetching}
      >
        <table className="w-full caption-bottom text-sm">
          <TableHeader className="sticky top-0 z-10 bg-card/95 backdrop-blur">
            <TableRow>
              <TableHead className="w-[18%]">Company Name</TableHead>
              <TableHead className="w-[28%]">Ledger Name</TableHead>
              <TableHead className="w-[17%] text-right">On Account Sum</TableHead>
              <TableHead className="w-[17%] text-right">Ledger Outstanding Sum</TableHead>
              <TableHead className="w-[20%] text-right">Auto FIFO Basis Bill Outstanding</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {isInitialLoad ? (
              Array.from({ length: 8 }).map((_, i) => (
                <TableRow key={`sk-${i}`}>
                  <TableCell colSpan={5} className="py-3">
                    <div className="h-4 w-full animate-pulse rounded bg-muted" />
                  </TableCell>
                </TableRow>
              ))
            ) : rows.length === 0 ? (
              <TableRow>
                <TableCell colSpan={5} className="py-10 text-center text-sm text-muted-foreground">
                  No ledgers match the selected filters.
                </TableCell>
              </TableRow>
            ) : (
              rows.map((row) => (
                <TableRow key={`${row.companyId}-${row.ledgerId}`}>
                  <TableCell className="max-w-[14rem] truncate text-xs text-muted-foreground">
                    {row.companyName || "—"}
                  </TableCell>
                  <TableCell className="max-w-[22rem]">
                    <div className="truncate font-medium">{row.ledgerName}</div>
                    {(row.under || row.category) ? (
                      <div className="truncate text-[11px] text-muted-foreground">
                        {[row.under, row.category].filter(Boolean).join(" · ")}
                      </div>
                    ) : null}
                  </TableCell>
                  <TableCell className="whitespace-nowrap text-right">
                    <DrCrAmount amount={row.onAccountSum} />
                  </TableCell>
                  <TableCell className="whitespace-nowrap text-right">
                    <DrCrAmount amount={row.ledgerOutstandingSum} />
                  </TableCell>
                  <TableCell className="whitespace-nowrap text-right">
                    <div className="flex flex-col items-end gap-0.5">
                      <DrCrAmount amount={row.autoFifoBillOutstanding} />
                      <span className="rounded bg-secondary px-1.5 py-0.5 text-[10px] font-medium text-muted-foreground">
                        {row.openBillsAfterFifo} / {row.openBillsBeforeFifo} bills open
                      </span>
                    </div>
                  </TableCell>
                </TableRow>
              ))
            )}
          </TableBody>
        </table>
      </div>
    </div>
  );
}
