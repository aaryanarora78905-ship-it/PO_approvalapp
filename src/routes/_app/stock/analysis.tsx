import { Fragment, useEffect, useMemo, useRef, useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ChevronDown, ChevronRight, CircleHelp, ListFilter, Loader2, Search, Square, X } from "lucide-react";
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle, SheetTrigger } from "@/components/ui/sheet";
import { Checkbox } from "@/components/ui/checkbox";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { ScrollArea } from "@/components/ui/scroll-area";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { cn } from "@/lib/utils";
import {
  formatKg,
  getStockAnalysisCompanies,
  queryStockAnalysisDetail,
  queryStockAnalysisReport,
  type StockAnalysisReportType,
} from "@/lib/stock-analysis-api";

export const Route = createFileRoute("/_app/stock/analysis")({
  head: () => ({ meta: [{ title: "Stock Analysis — PO Portal" }] }),
  component: StockAnalysisPage,
});

const REPORT_TABS: { key: StockAnalysisReportType; label: string }[] = [
  { key: 0, label: "Company" },
  { key: 1, label: "Item wise" },
  { key: 2, label: "Date wise" },
];

const PAGE_SIZE = 40;

function todayIso() {
  const d = new Date();
  const m = String(d.getMonth() + 1).padStart(2, "0");
  const day = String(d.getDate()).padStart(2, "0");
  return `${d.getFullYear()}-${m}-${day}`;
}

function monthStartIso() {
  const d = new Date();
  const m = String(d.getMonth() + 1).padStart(2, "0");
  return `${d.getFullYear()}-${m}-01`;
}

function isTotalRow(row: Record<string, string>) {
  const company = row.CompanyName ?? row.companyName ?? "";
  return company.includes("Total");
}

function isItemRow(row: Record<string, string>, reportType: StockAnalysisReportType) {
  if (reportType !== 1 || isTotalRow(row)) return false;
  const name = row.ItemName ?? row.itemName ?? "";
  const code = row.ItemCode ?? row.itemCode ?? "";
  return name.length > 0 && !name.includes("Total") && code.length > 0;
}

type ColumnFilter = {
  text?: string;
  /** Whitelist of cell values; undefined = all values allowed (Excel-style value filter off). */
  allowed?: string[];
};

function cellValue(row: Record<string, string>, col: string) {
  return row[col] ?? "";
}

function columnFilterActive(f: ColumnFilter | undefined) {
  if (!f) return false;
  if ((f.text ?? "").trim().length > 0) return true;
  return f.allowed !== undefined;
}

function rowMatchesRowFilter(row: Record<string, string>, rowFilter: string) {
  const q = rowFilter.trim().toLowerCase();
  if (!q) return true;
  return Object.values(row).some((v) => v.toLowerCase().includes(q));
}

function rowMatchesColumnFilters(
  row: Record<string, string>,
  filters: Record<string, ColumnFilter>,
  opts?: { omitColumn?: string },
) {
  for (const [col, f] of Object.entries(filters)) {
    if (!columnFilterActive(f)) continue;
    if (opts?.omitColumn === col) continue;
    const val = cellValue(row, col);
    const text = (f.text ?? "").trim();
    if (text && !val.toLowerCase().includes(text.toLowerCase())) return false;
    if (f.allowed !== undefined && !f.allowed.includes(val)) return false;
  }
  return true;
}

function StockAnalysisPage() {
  const [dateFrom, setDateFrom] = useState(monthStartIso);
  const [dateTo, setDateTo] = useState(todayIso);
  const [reportType, setReportType] = useState<StockAnalysisReportType>(1);
  const [selectedCos, setSelectedCos] = useState<string[]>([]);
  const [companyFilter, setCompanyFilter] = useState("");
  const [companyDropdownOpen, setCompanyDropdownOpen] = useState(false);
  const companyDropdownRef = useRef<HTMLDivElement>(null);
  const [rowFilter, setRowFilter] = useState("");
  const [columnFilters, setColumnFilters] = useState<Record<string, ColumnFilter>>({});
  const [page, setPage] = useState(0);
  const [expanded, setExpanded] = useState<string | null>(null);
  const [submitted, setSubmitted] = useState<{
    companyNames: string[];
    dateFrom: string;
    dateTo: string;
    reportType: StockAnalysisReportType;
  } | null>(null);
  const [searchNonce, setSearchNonce] = useState(0);
  const queryClient = useQueryClient();

  const companiesQuery = useQuery({
    queryKey: ["stock-analysis-companies"],
    queryFn: getStockAnalysisCompanies,
    staleTime: 30 * 60_000,
  });

  const companies = companiesQuery.data ?? [];
  const filteredCompanies = useMemo(() => {
    const q = companyFilter.trim().toLowerCase();
    if (!q) return companies;
    return companies.filter((c) => c.toLowerCase().includes(q));
  }, [companies, companyFilter]);

  const reportQuery = useQuery({
    queryKey: ["stock-analysis-report", submitted, searchNonce],
    queryFn: ({ signal }) => queryStockAnalysisReport(submitted!, signal),
    enabled: !!submitted,
    staleTime: Infinity,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
  });

  const expandedKey = expanded;
  const detailParts = expandedKey?.split("\t") ?? [];
  const detailQuery = useQuery({
    queryKey: ["stock-analysis-detail", expandedKey, submitted?.dateTo],
    queryFn: ({ signal }) =>
      queryStockAnalysisDetail(
        {
          companyName: detailParts[0],
          itemCode: detailParts[1],
          asOf: submitted!.dateTo,
        },
        signal,
      ),
    enabled: !!submitted && detailParts.length === 2 && submitted.reportType === 1,
    staleTime: 5 * 60_000,
    refetchOnWindowFocus: false,
  });

  const displayColumns = useMemo(() => {
    const cols = reportQuery.data?.columns ?? [];
    if (cols.some((c) => c.toLowerCase() === "itemcode")) {
      const prefer = [
        "CompanyName",
        "MainGroup",
        "ItemCode",
        "SubGroupName",
        "ItemName",
        "Op.Factory Owned",
        "Purchase",
        "Total Production Own+JW",
        "Total Consumption Own+JW",
        "Sales",
        "Cl.Factory Owned",
      ];
      const ordered = prefer.filter((p) => cols.some((c) => c.toLowerCase() === p.toLowerCase()));
      const rest = cols.filter((c) => !ordered.some((o) => o.toLowerCase() === c.toLowerCase()));
      return [...ordered, ...rest];
    }
    return cols;
  }, [reportQuery.data?.columns]);

  const reportRows = reportQuery.data?.rows ?? [];

  const columnUniqueValues = useMemo(() => {
    const map: Record<string, string[]> = {};
    for (const col of displayColumns) {
      const set = new Set<string>();
      for (const row of reportRows) {
        if (!rowMatchesRowFilter(row, rowFilter)) continue;
        if (!rowMatchesColumnFilters(row, columnFilters, { omitColumn: col })) continue;
        set.add(cellValue(row, col));
      }
      map[col] = [...set].sort((a, b) => a.localeCompare(b, undefined, { numeric: true, sensitivity: "base" }));
    }
    return map;
  }, [reportRows, displayColumns, rowFilter, columnFilters]);

  const filteredRows = useMemo(() => {
    return reportRows.filter(
      (row) => rowMatchesRowFilter(row, rowFilter) && rowMatchesColumnFilters(row, columnFilters),
    );
  }, [reportRows, rowFilter, columnFilters]);

  const hasColumnFilters = useMemo(
    () => Object.values(columnFilters).some(columnFilterActive),
    [columnFilters],
  );

  useEffect(() => {
    if (!companyDropdownOpen) return;
    function onPointerDown(e: MouseEvent) {
      if (companyDropdownRef.current?.contains(e.target as Node)) return;
      setCompanyDropdownOpen(false);
      setCompanyFilter("");
    }
    document.addEventListener("mousedown", onPointerDown);
    return () => document.removeEventListener("mousedown", onPointerDown);
  }, [companyDropdownOpen]);

  const pageCount = Math.max(1, Math.ceil(filteredRows.length / PAGE_SIZE));
  const pageRows = filteredRows.slice(page * PAGE_SIZE, page * PAGE_SIZE + PAGE_SIZE);

  function toggleCompany(name: string) {
    setSelectedCos((prev) =>
      prev.includes(name) ? prev.filter((c) => c !== name) : [...prev, name],
    );
  }

  function removeCompany(name: string, e?: React.MouseEvent) {
    e?.stopPropagation();
    setSelectedCos((prev) => prev.filter((c) => c !== name));
  }

  function patchColumnFilter(col: string, patch: Partial<ColumnFilter>) {
    setColumnFilters((prev) => {
      const cur = prev[col] ?? {};
      const merged: ColumnFilter = { ...cur, ...patch };
      if (patch.text !== undefined && !patch.text.trim()) delete merged.text;
      if (patch.allowed === undefined && "allowed" in patch) delete merged.allowed;
      const next = { ...prev };
      if (columnFilterActive(merged)) next[col] = merged;
      else delete next[col];
      return next;
    });
    setPage(0);
  }

  function setColumnTextFilter(col: string, text: string) {
    patchColumnFilter(col, { text });
  }

  function setColumnAllowed(col: string, allowed: string[] | undefined) {
    patchColumnFilter(col, { allowed });
  }

  function clearColumnFilters() {
    setColumnFilters({});
    setPage(0);
  }

  function selectAllFiltered() {
    setSelectedCos((prev) => {
      const set = new Set(prev);
      for (const c of filteredCompanies) set.add(c);
      return [...set];
    });
  }

  function clearCompanies() {
    setSelectedCos([]);
  }

  function onSearch() {
    if (selectedCos.length === 0) {
      toast.error("Select at least one company.");
      return;
    }
    if (!dateFrom || !dateTo) {
      toast.error("Both dates are required.");
      return;
    }
    if (dateTo < dateFrom) {
      toast.error("Date to is before date from.");
      return;
    }
    setPage(0);
    setRowFilter("");
    setColumnFilters({});
    setExpanded(null);
    setSearchNonce((n) => n + 1);
    setSubmitted({
      companyNames: [...selectedCos],
      dateFrom,
      dateTo,
      reportType,
    });
  }

  function onAbort() {
    void queryClient.cancelQueries({ queryKey: ["stock-analysis-report"] });
    void queryClient.cancelQueries({ queryKey: ["stock-analysis-detail"] });
  }

  function toggleExpand(row: Record<string, string>) {
    const company = row.CompanyName ?? "";
    const item = row.ItemCode ?? "";
    const key = `${company}\t${item}`;
    setExpanded((prev) => (prev === key ? null : key));
  }

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight md:text-3xl">Stock analysis</h1>
          <p className="mt-1 max-w-3xl text-sm text-muted-foreground">
            Production stock book (RM, SF, FG). Closing is factory-owned warehouse stock. Item wise: expand a row for
            godown book and roll cards (transfer-screen rolls; Despatch until invoice).
          </p>
        </div>
        <Sheet>
          <SheetTrigger asChild>
            <Button type="button" variant="outline" size="sm">
              <CircleHelp className="mr-2 h-4 w-4" />
              How this report is made
            </Button>
          </SheetTrigger>
          <SheetContent side="right" className="w-full overflow-y-auto sm:max-w-md">
            <SheetHeader>
              <SheetTitle>How this report is made</SheetTitle>
              <SheetDescription>Factory-owned stock. Store and Store Department are left out.</SheetDescription>
            </SheetHeader>
            <div className="mt-4 space-y-4 text-sm leading-relaxed">
              <p>
                <span className="font-medium">Opening</span> is the warehouse at the end of the day before From.
                <span className="font-medium"> Closing</span> is the warehouse at the end of To. Both are today&apos;s
                godown balance, with the movements after that day reversed. Run two ranges back to back and the first
                closing is the next opening.
              </p>
              <p>
                <span className="font-medium">RM, FG and consumables.</span> Purchase, production, consumption, sales,
                transfers and adjustments are the kilograms on warehouse inwards and outwards.
              </p>
              <p>
                <span className="font-medium">SF fabric (item codes starting with WIP).</span> Those columns come from
                the rolls instead: godown transfers, lamination, outside-roll purchase, and a sale only when the roll is
                invoiced. A roll that leaves the loom for Roll Material is an outward and an inward. It is not
                production, because the factory total does not go up.
              </p>
              <p>
                Lamination is production and consumption. The unlaminated item is consumed. The laminated item is
                produced. A roll sent to the FIBC or small-bag godown is consumption.
              </p>
              <p>
                A row foots as opening + purchase + production + inward − sales − consumption − outward − adjustment.
                Inward and outward cancel on a move between two counted godowns. Job-work columns are shown beside
                this. They are not added into factory opening or closing.
              </p>
              <p>
                Expand an item for the rolls sitting in each godown on the To date. Each godown shows the roll
                count and the weight, the same way the roll mail stock list does. Movement is used to work out
                where the roll was. It is not listed. A roll in Despatch stays on the card until the tax invoice.
              </p>
            </div>
          </SheetContent>
        </Sheet>
      </div>

      <div className="flex flex-wrap gap-2">
        {REPORT_TABS.map((tab) => (
          <Button
            key={tab.key}
            type="button"
            size="sm"
            variant={reportType === tab.key ? "default" : "outline"}
            onClick={() => setReportType(tab.key)}
          >
            {tab.label}
          </Button>
        ))}
      </div>

      <div className="grid gap-4 rounded-xl border border-border bg-card p-4 shadow-sm lg:grid-cols-[minmax(14rem,1fr)_minmax(14rem,1.2fr)_auto]">
        <div className="space-y-1.5">
          <Label htmlFor="sa-from">From</Label>
          <Input id="sa-from" type="date" className="bg-background shadow-sm" value={dateFrom} onChange={(e) => setDateFrom(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label htmlFor="sa-to">To</Label>
          <Input id="sa-to" type="date" className="bg-background shadow-sm" value={dateTo} onChange={(e) => setDateTo(e.target.value)} />
        </div>
        <div className="flex flex-wrap items-end gap-2 lg:col-span-1">
          <Button type="button" onClick={onSearch} disabled={reportQuery.isFetching}>
            {reportQuery.isFetching ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Search className="mr-2 h-4 w-4" />}
            Run report
          </Button>
          {reportQuery.isFetching && (
            <Button type="button" variant="outline" onClick={onAbort}>
              <Square className="mr-2 h-4 w-4" />
              Abort
            </Button>
          )}
        </div>
      </div>

      <div ref={companyDropdownRef} className="relative rounded-xl border border-border bg-card p-4 shadow-sm">
        <Label className="mb-2 block">Companies</Label>
        <div
          className={cn(
            "flex w-full min-h-10 items-center gap-2 rounded-md border border-input bg-background px-2 py-1.5 text-sm shadow-sm",
            !companyDropdownOpen && "cursor-pointer",
          )}
          onClick={() => {
            if (!companyDropdownOpen) setCompanyDropdownOpen(true);
          }}
        >
          <div className="flex min-w-0 flex-1 flex-wrap items-center gap-1.5">
            {companyDropdownOpen ? (
              <input
                type="text"
                autoFocus
                className="min-w-[12rem] flex-1 bg-transparent px-1 py-0.5 outline-none placeholder:text-muted-foreground"
                placeholder="Type to find companies…"
                value={companyFilter}
                onClick={(e) => e.stopPropagation()}
                onChange={(e) => setCompanyFilter(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === "Escape") {
                    setCompanyDropdownOpen(false);
                    setCompanyFilter("");
                  }
                }}
              />
            ) : selectedCos.length === 0 ? (
              <span className="px-1 text-muted-foreground">Click to select companies…</span>
            ) : (
              selectedCos.map((name) => (
                <span
                  key={name}
                  className="inline-flex max-w-full items-center gap-1 rounded-full border border-border bg-muted/80 py-0.5 pl-2.5 pr-1 text-xs font-medium"
                >
                  <span className="truncate">{name}</span>
                  <button
                    type="button"
                    className="rounded-full p-0.5 hover:bg-background/80"
                    aria-label={`Remove ${name}`}
                    onClick={(e) => removeCompany(name, e)}
                  >
                    <X className="h-3 w-3 shrink-0 opacity-70" />
                  </button>
                </span>
              ))
            )}
          </div>
          <button
            type="button"
            className="rounded p-1 hover:bg-muted/60"
            aria-expanded={companyDropdownOpen}
            aria-label={companyDropdownOpen ? "Close company list" : "Open company list"}
            onClick={(e) => {
              e.stopPropagation();
              setCompanyDropdownOpen((o) => {
                if (o) setCompanyFilter("");
                return !o;
              });
            }}
          >
            <ChevronDown
              className={cn("h-4 w-4 text-muted-foreground transition-transform", companyDropdownOpen && "rotate-180")}
            />
          </button>
        </div>
        {!companyDropdownOpen && selectedCos.length > 0 && (
          <p className="mt-1.5 text-xs text-muted-foreground">{selectedCos.length} selected — click bar to change</p>
        )}
        {companyDropdownOpen && (
          <div className="absolute left-4 right-4 top-full z-50 mt-1 rounded-md border border-border bg-popover p-2 shadow-lg">
            <div className="mb-2 flex flex-wrap items-center justify-between gap-2 border-b border-border/60 pb-2">
              <span className="text-xs text-muted-foreground">{selectedCos.length} selected</span>
              <div className="flex gap-2">
                <Button type="button" size="sm" variant="outline" onClick={() => selectAllFiltered()}>
                  All shown
                </Button>
                <Button type="button" size="sm" variant="ghost" onClick={() => clearCompanies()}>
                  Clear
                </Button>
              </div>
            </div>
            <div className="max-h-52 space-y-0.5 overflow-y-auto text-sm">
              {companiesQuery.isLoading && <p className="p-2 text-muted-foreground">Loading companies…</p>}
              {!companiesQuery.isLoading && filteredCompanies.length === 0 && (
                <p className="p-2 text-muted-foreground">No companies match your search.</p>
              )}
              {filteredCompanies.map((name) => (
                <label
                  key={name}
                  className="flex cursor-pointer items-center gap-2 rounded px-2 py-1 hover:bg-muted/60"
                >
                  <input
                    type="checkbox"
                    className="h-4 w-4"
                    checked={selectedCos.includes(name)}
                    onChange={() => toggleCompany(name)}
                  />
                  <span className="leading-snug">{name}</span>
                </label>
              ))}
            </div>
          </div>
        )}
      </div>

      {submitted && reportQuery.data?.note && (
        <p className="text-sm text-muted-foreground">{reportQuery.data.note}</p>
      )}

      {submitted && !reportQuery.isFetching && reportQuery.data && (
        <div className="space-y-3">
          <div className="flex flex-wrap items-center gap-3">
            <Input
              className="max-w-sm bg-background shadow-sm"
              placeholder="Filter rows…"
              value={rowFilter}
              onChange={(e) => {
                setRowFilter(e.target.value);
                setPage(0);
              }}
            />
            {hasColumnFilters && (
              <Button type="button" size="sm" variant="ghost" onClick={clearColumnFilters}>
                Clear column filters
              </Button>
            )}
            <span className="text-sm text-muted-foreground">
              {filteredRows.length.toLocaleString()} rows
              {filteredRows.length > PAGE_SIZE && ` · page ${page + 1} of ${pageCount}`}
            </span>
            {pageCount > 1 && (
              <div className="flex gap-1">
                <Button type="button" size="sm" variant="outline" disabled={page <= 0} onClick={() => setPage((p) => p - 1)}>
                  Prev
                </Button>
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  disabled={page >= pageCount - 1}
                  onClick={() => setPage((p) => p + 1)}
                >
                  Next
                </Button>
              </div>
            )}
          </div>

          <div className="overflow-x-auto rounded-xl border border-border bg-card shadow-sm">
            <table className="w-full min-w-[720px] border-collapse text-sm">
              <thead>
                <tr className="border-b border-border bg-muted/50 text-left text-xs font-medium uppercase tracking-wide text-muted-foreground">
                  {submitted.reportType === 1 && <th className="w-8 p-2" />}
                  {displayColumns.map((col) => (
                    <th key={col} className="min-w-[9.5rem] whitespace-nowrap px-5 py-3">
                      {col}
                    </th>
                  ))}
                </tr>
                <tr className="border-b border-border bg-muted/30">
                  {submitted.reportType === 1 && <th className="w-8 p-1" />}
                  {displayColumns.map((col) => (
                    <th key={`f-${col}`} className="min-w-[9.5rem] px-4 py-2 font-normal normal-case">
                      <StockColumnFilter
                        column={col}
                        filter={columnFilters[col]}
                        uniqueValues={columnUniqueValues[col] ?? []}
                        onTextChange={(text) => setColumnTextFilter(col, text)}
                        onAllowedChange={(allowed) => setColumnAllowed(col, allowed)}
                      />
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {pageRows.map((row, idx) => {
                  const expand = isItemRow(row, submitted.reportType);
                  const company = row.CompanyName ?? "";
                  const item = row.ItemCode ?? "";
                  const key = `${company}\t${item}`;
                  const isOpen = expanded === key;
                  return (
                    <Fragment key={`${idx}-${company}-${item}`}>
                      <tr
                        className={cn(
                          "border-b border-border/60",
                          isTotalRow(row) && "bg-primary/10 font-medium",
                          expand && "cursor-pointer hover:bg-muted/40",
                        )}
                        onClick={() => expand && toggleExpand(row)}
                      >
                        {submitted.reportType === 1 && (
                          <td className="p-2 text-muted-foreground">
                            {expand ? isOpen ? <ChevronDown className="h-4 w-4" /> : <ChevronRight className="h-4 w-4" /> : null}
                          </td>
                        )}
                        {displayColumns.map((col) => (
                          <td key={col} className="whitespace-nowrap px-5 py-3 tabular-nums">
                            {row[col] ?? ""}
                          </td>
                        ))}
                      </tr>
                      {expand && isOpen && (
                        <tr className="bg-muted/20">
                          <td colSpan={displayColumns.length + 1} className="p-3">
                            <ItemBookDetail
                              company={company}
                              itemCode={item}
                              itemName={row.ItemName ?? ""}
                              loading={detailQuery.isFetching}
                              error={detailQuery.error}
                              data={detailQuery.data}
                            />
                          </td>
                        </tr>
                      )}
                    </Fragment>
                  );
                })}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {reportQuery.isError && (
        <p className="text-sm text-destructive">{reportQuery.error instanceof Error ? reportQuery.error.message : "Report failed"}</p>
      )}
    </div>
  );
}

function StockColumnFilter({
  column,
  filter,
  uniqueValues,
  onTextChange,
  onAllowedChange,
}: {
  column: string;
  filter: ColumnFilter | undefined;
  uniqueValues: string[];
  onTextChange: (text: string) => void;
  onAllowedChange: (allowed: string[] | undefined) => void;
}) {
  const [open, setOpen] = useState(false);
  const [valueSearch, setValueSearch] = useState("");

  const text = filter?.text ?? "";
  const allowed = filter?.allowed;
  const valueFilterOn = allowed !== undefined;
  const allSelected = !valueFilterOn;

  const checkedSet = useMemo(() => {
    if (valueFilterOn) return new Set(allowed);
    return new Set(uniqueValues);
  }, [valueFilterOn, allowed, uniqueValues]);

  const shownValues = useMemo(() => {
    const q = valueSearch.trim().toLowerCase();
    if (!q) return uniqueValues;
    return uniqueValues.filter((v) => {
      const label = v.length === 0 ? "(blank)" : v;
      return label.toLowerCase().includes(q) || v.toLowerCase().includes(q);
    });
  }, [uniqueValues, valueSearch]);

  function syncAllowed(next: Set<string>) {
    if (next.size >= uniqueValues.length && uniqueValues.every((v) => next.has(v))) {
      onAllowedChange(undefined);
      return;
    }
    onAllowedChange([...next]);
  }

  function toggleValue(value: string, on: boolean) {
    const next = new Set(allSelected ? uniqueValues : checkedSet);
    if (on) next.add(value);
    else next.delete(value);
    syncAllowed(next);
  }

  function selectAllShown() {
    const next = new Set(allSelected ? uniqueValues : checkedSet);
    for (const v of shownValues) next.add(v);
    syncAllowed(next);
  }

  function clearAllShown() {
    const next = new Set(allSelected ? uniqueValues : checkedSet);
    for (const v of shownValues) next.delete(v);
    syncAllowed(next);
  }

  const pickActive = valueFilterOn;

  return (
    <div className="flex min-w-[4.5rem] items-center gap-0.5" onClick={(e) => e.stopPropagation()}>
      <Input
        className="h-8 min-w-0 flex-1 bg-background text-xs shadow-sm"
        placeholder="Filter…"
        value={text}
        onChange={(e) => onTextChange(e.target.value)}
        aria-label={`Text filter for ${column}`}
      />
      <Popover
        open={open}
        onOpenChange={(o) => {
          setOpen(o);
          if (!o) setValueSearch("");
        }}
      >
        <PopoverTrigger asChild>
          <Button
            type="button"
            variant={pickActive ? "secondary" : "outline"}
            size="icon"
            className="h-8 w-8 shrink-0"
            aria-label={`Value filter for ${column}`}
            title="Select values"
          >
            <ListFilter className="h-3.5 w-3.5" />
          </Button>
        </PopoverTrigger>
        <PopoverContent className="w-72 p-2" align="start" onClick={(e) => e.stopPropagation()}>
          <p className="mb-2 text-xs font-medium text-foreground">Filter: {column}</p>
          <Input
            className="mb-2 h-8 bg-background text-xs"
            placeholder="Search values…"
            value={valueSearch}
            onChange={(e) => setValueSearch(e.target.value)}
          />
          <div className="mb-2 flex flex-wrap gap-1">
            <Button type="button" size="sm" variant="outline" className="h-7 text-xs" onClick={selectAllShown}>
              Select all
            </Button>
            <Button type="button" size="sm" variant="outline" className="h-7 text-xs" onClick={clearAllShown}>
              Deselect all
            </Button>
            {pickActive && (
              <Button
                type="button"
                size="sm"
                variant="ghost"
                className="h-7 text-xs"
                onClick={() => onAllowedChange(undefined)}
              >
                Clear value filter
              </Button>
            )}
          </div>
          <ScrollArea className="h-52 rounded-md border border-border/60">
            <div className="p-1">
              {shownValues.length === 0 ? (
                <p className="px-2 py-3 text-xs text-muted-foreground">No values</p>
              ) : (
                shownValues.map((value) => {
                  const label = value.length === 0 ? "(blank)" : value;
                  const on = checkedSet.has(value);
                  return (
                    <label
                      key={value || "__blank__"}
                      className="flex cursor-pointer items-start gap-2 rounded-sm px-2 py-1.5 text-xs hover:bg-muted/60"
                    >
                      <Checkbox
                        checked={on}
                        onCheckedChange={(c) => toggleValue(value, c === true)}
                        className="mt-0.5"
                      />
                      <span className="min-w-0 break-words leading-snug">{label}</span>
                    </label>
                  );
                })
              )}
            </div>
          </ScrollArea>
          <p className="mt-2 text-[11px] text-muted-foreground">
            {uniqueValues.length.toLocaleString()} distinct · {checkedSet.size.toLocaleString()} selected
          </p>
        </PopoverContent>
      </Popover>
    </div>
  );
}

function ItemBookDetail({
  company,
  itemCode,
  itemName,
  loading,
  error,
  data,
}: {
  company: string;
  itemCode: string;
  itemName: string;
  loading: boolean;
  error: Error | null;
  data: Awaited<ReturnType<typeof queryStockAnalysisDetail>> | undefined;
}) {
  if (loading) {
    return (
      <p className="flex items-center gap-2 text-sm text-muted-foreground">
        <Loader2 className="h-4 w-4 animate-spin" />
        Loading godown book for {itemCode}…
      </p>
    );
  }
  if (error) {
    return <p className="text-sm text-destructive">{error.message}</p>;
  }
  if (!data) return null;

  const rollsByPlace = new Map<string, typeof data.rolls>();
  for (const r of data.rolls) {
    const list = rollsByPlace.get(r.place) ?? [];
    list.push(r);
    rollsByPlace.set(r.place, list);
  }

  const bookByPlace = new Map(data.godowns.map((g) => [g.place, g]));
  const places = [...new Set([...rollsByPlace.keys(), ...data.godowns.map((g) => g.place)])].sort((a, b) => {
    const aRolls = rollsByPlace.get(a)?.length ?? 0;
    const bRolls = rollsByPlace.get(b)?.length ?? 0;
    if (aRolls > 0 && bRolls === 0) return -1;
    if (bRolls > 0 && aRolls === 0) return 1;
    return a.localeCompare(b);
  });

  return (
    <div className="space-y-3 rounded-lg border border-border/80 bg-background p-3">
      <p className="text-sm font-medium">
        {company} · {itemName} ({itemCode}) · book total {formatKg(data.totalKg)} kg
      </p>
      <p className="text-xs text-muted-foreground">
        Rolls in each godown on this date. Count and weight, as on the roll mail. Godowns with rolls are listed first.
      </p>
      <div className="space-y-3">
        {places.map((place) => {
          const rolls = rollsByPlace.get(place) ?? [];
          const book = bookByPlace.get(place);
          const rollKg = rolls.reduce((sum, r) => sum + r.kg, 0);
          return (
            <div key={place} className="rounded-md border border-border/60 p-2">
              <div className="border-b border-border/40 pb-1">
                <div className="text-sm font-medium">{place}</div>
                {rolls.length > 0 ? (
                  <div className="text-sm font-medium tabular-nums">
                    {rolls.length} roll{rolls.length === 1 ? "" : "s"} · {formatKg(rollKg)} kg
                  </div>
                ) : (
                  <div className="text-sm tabular-nums text-muted-foreground">
                    0 rolls · book {formatKg(book?.kg ?? 0)} kg
                  </div>
                )}
              </div>
              {book?.note && <p className="mt-1 text-xs text-amber-700 dark:text-amber-400">{book.note}</p>}
              {rolls.length > 0 && book && Math.abs(book.kg - rollKg) > 0.05 && (
                <p className="mt-1 text-xs text-muted-foreground">Warehouse book {formatKg(book.kg)} kg</p>
              )}
              {rolls.length > 0 ? (
                <ul className="mt-2 max-h-48 space-y-0.5 overflow-y-auto text-xs">
                  {rolls.map((r) => (
                    <li key={r.rollNo} className="flex justify-between gap-2 tabular-nums">
                      <span className="truncate font-mono">{r.rollNo}</span>
                      <span>{formatKg(r.kg)}</span>
                    </li>
                  ))}
                </ul>
              ) : null}
            </div>
          );
        })}
      </div>
    </div>
  );
}