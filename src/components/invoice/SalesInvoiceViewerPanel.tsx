import { useEffect, useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { CalendarRange, Download, Eye, Loader2, Search, X } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { InvoiceTypeBadge, SalesInvoiceDetailDialog } from "@/components/invoice/SalesInvoiceDetailDialog";
import {
  downloadSalesInvoicePdf,
  formatInvoiceAmount,
  formatInvoiceDate,
  getSalesInvoiceCompanies,
  rowKey,
  searchSalesInvoices,
  type SalesInvoiceKey,
  type SalesInvoiceSearchRow,
  type SalesInvoiceTypeFilter,
} from "@/lib/sales-invoice-viewer-api";
import { cn } from "@/lib/utils";

const ALL_COMPANIES = "all";
const TYPE_TABS: { id: SalesInvoiceTypeFilter; label: string }[] = [
  { id: "all", label: "All" },
  { id: "domestic", label: "Domestic" },
  { id: "export", label: "Export" },
];

function keyId(key: SalesInvoiceKey): string {
  return `${key.type}|${key.companyId}|${key.suffix ?? ""}|${key.invNo}|${key.merchant ? 1 : 0}`;
}

function RowActions({
  row,
  downloading,
  onView,
  onDownload,
  compact,
}: {
  row: SalesInvoiceSearchRow;
  downloading: boolean;
  onView: () => void;
  onDownload: () => void;
  compact?: boolean;
}) {
  return (
    <div className={cn("flex gap-2", compact ? "justify-end" : "")}>
      <Button
        type="button"
        variant="outline"
        size="sm"
        className={cn("gap-1.5", compact ? "h-8" : "h-11 min-h-[44px] flex-1 text-sm")}
        onClick={onView}
        aria-label={`View invoice ${row.displayNo}`}
      >
        <Eye className="h-4 w-4" />
        View
      </Button>
      <Button
        type="button"
        size="sm"
        className={cn("gap-1.5", compact ? "h-8" : "h-11 min-h-[44px] flex-1 text-sm")}
        disabled={downloading}
        onClick={onDownload}
        aria-label={`Download PDF for invoice ${row.displayNo}`}
      >
        {downloading ? <Loader2 className="h-4 w-4 animate-spin" /> : <Download className="h-4 w-4" />}
        {compact ? "PDF" : "Download PDF"}
      </Button>
    </div>
  );
}

function InvoiceCard({
  row,
  showCompany,
  downloading,
  onView,
  onDownload,
}: {
  row: SalesInvoiceSearchRow;
  showCompany: boolean;
  downloading: boolean;
  onView: () => void;
  onDownload: () => void;
}) {
  return (
    <article className="rounded-2xl border border-border bg-card p-3.5 shadow-soft">
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-1.5">
            <InvoiceTypeBadge type={row.type} />
            {row.cancelled ? (
              <span className="rounded bg-destructive/10 px-1.5 text-[10px] font-semibold uppercase text-destructive">
                Cancelled
              </span>
            ) : null}
            <span className="text-[11px] text-muted-foreground">{formatInvoiceDate(row.invDate)}</span>
          </div>
          <h3 className="mt-1 break-all text-[15px] font-semibold leading-snug">{row.displayNo}</h3>
          <p className="mt-0.5 line-clamp-2 break-words text-sm" title={row.buyerName}>{row.buyerName || "—"}</p>
          {showCompany ? (
            <p className="mt-0.5 line-clamp-2 break-words text-xs text-muted-foreground">{row.companyName}</p>
          ) : null}
        </div>
        <div className="max-w-[45%] shrink-0 text-right">
          <p className="break-words text-sm font-semibold tabular-nums">{formatInvoiceAmount(row.amount, row.currency)}</p>
          {row.suffix ? <p className="text-[11px] text-muted-foreground">FY {row.suffix}</p> : null}
        </div>
      </div>
      <div className="mt-3">
        <RowActions row={row} downloading={downloading} onView={onView} onDownload={onDownload} />
      </div>
    </article>
  );
}

export function SalesInvoiceViewerPanel() {
  const [type, setType] = useState<SalesInvoiceTypeFilter>("all");
  const [companyId, setCompanyId] = useState(ALL_COMPANIES);
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [fromDate, setFromDate] = useState("");
  const [toDate, setToDate] = useState("");
  const [selected, setSelected] = useState<SalesInvoiceKey | null>(null);
  const [downloading, setDownloading] = useState<string | null>(null);

  useEffect(() => {
    const t = window.setTimeout(() => setSearch(searchInput.trim()), 350);
    return () => window.clearTimeout(t);
  }, [searchInput]);

  const companiesQuery = useQuery({
    queryKey: ["sales-invoice-viewer-companies"],
    queryFn: getSalesInvoiceCompanies,
    staleTime: 30 * 60_000,
  });
  const companies = companiesQuery.data ?? [];

  const searchQuery = useQuery({
    queryKey: ["sales-invoice-viewer-search", type, companyId, search, fromDate, toDate],
    queryFn: ({ signal }) =>
      searchSalesInvoices(
        {
          type,
          companyId: companyId === ALL_COMPANIES ? undefined : companyId,
          search,
          fromDate: fromDate || undefined,
          toDate: toDate || undefined,
          limit: 100,
        },
        signal,
      ),
    placeholderData: keepPreviousData,
    staleTime: 60_000,
    retry: 1,
    refetchOnWindowFocus: false,
  });

  const result = searchQuery.data;
  const items = result?.items ?? [];
  const showCompany = companyId === ALL_COMPANIES;
  const loadingFirst = searchQuery.isLoading;
  const hasDates = Boolean(fromDate || toDate);

  const rangeLabel = !result
    ? ""
    : result.allTime
      ? "All dates"
      : `${formatInvoiceDate(result.fromDate)} – ${formatInvoiceDate(result.toDate)}`;

  async function download(key: SalesInvoiceKey) {
    const id = keyId(key);
    setDownloading(id);
    try {
      const name = await downloadSalesInvoicePdf(key);
      toast.success(`Downloaded ${name}`);
    } catch (err: unknown) {
      toast.error(err instanceof Error ? err.message : "PDF download failed");
    } finally {
      setDownloading((current) => (current === id ? null : current));
    }
  }

  return (
    <div className="flex min-h-0 min-w-0 flex-1 flex-col gap-3 pb-24 md:pb-0">
      <div className="space-y-3 rounded-2xl border border-border bg-card p-3 shadow-soft sm:p-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="min-w-0">
            <h1 className="text-lg font-semibold tracking-tight sm:text-xl">Export / Domestic Invoices</h1>
            <p className="text-xs text-muted-foreground">Search, view &amp; download PDF for Domestic and Export sales invoices.</p>
          </div>
          <div
            className="grid w-full grid-cols-3 rounded-lg border border-border bg-muted/40 p-0.5 sm:inline-flex sm:w-auto"
            role="tablist"
            aria-label="Invoice type"
          >
            {TYPE_TABS.map((tab) => (
              <button
                key={tab.id}
                type="button"
                role="tab"
                aria-selected={type === tab.id}
                onClick={() => setType(tab.id)}
                className={cn(
                  "min-h-[44px] min-w-[4.5rem] rounded-md px-3 text-sm font-medium transition-colors sm:min-h-9",
                  type === tab.id
                    ? "bg-primary text-primary-foreground shadow-sm"
                    : "text-muted-foreground hover:bg-secondary hover:text-foreground",
                )}
              >
                {tab.label}
              </button>
            ))}
          </div>
        </div>

        <div className="relative">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
            placeholder="Search by Invoice No or Buyer Name..."
            className="h-12 bg-background pl-10 pr-10 text-base"
            inputMode="search"
            enterKeyHint="search"
            aria-label="Search by invoice number or buyer name"
          />
          {searchInput ? (
            <button
              type="button"
              className="absolute right-1 top-1/2 flex h-10 w-10 -translate-y-1/2 items-center justify-center rounded-md text-muted-foreground hover:bg-secondary"
              onClick={() => setSearchInput("")}
              aria-label="Clear search"
            >
              <X className="h-4 w-4" />
            </button>
          ) : null}
        </div>

        <div className="grid grid-cols-2 gap-2 md:grid-cols-[minmax(0,2fr)_minmax(0,1fr)_minmax(0,1fr)_auto]">
          <div className="col-span-2 min-w-0 space-y-1 md:col-span-1">
            <Label className="text-xs">Company</Label>
            <Select value={companyId} onValueChange={setCompanyId}>
              <SelectTrigger className="h-11 bg-background text-sm md:h-10" aria-label="Company">
                <SelectValue placeholder={companiesQuery.isLoading ? "Loading…" : "All companies"} />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value={ALL_COMPANIES}>All companies</SelectItem>
                {companies.map((c) => (
                  <SelectItem key={`${c.id}-${c.name}`} value={String(c.id)}>
                    {c.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
          <div className="min-w-0 space-y-1">
            <Label htmlFor="siv-from" className="text-xs">From</Label>
            <Input
              id="siv-from"
              type="date"
              value={fromDate}
              max={toDate || undefined}
              onChange={(e) => setFromDate(e.target.value)}
              className="h-11 bg-background text-sm md:h-10"
            />
          </div>
          <div className="min-w-0 space-y-1">
            <Label htmlFor="siv-to" className="text-xs">To</Label>
            <Input
              id="siv-to"
              type="date"
              value={toDate}
              min={fromDate || undefined}
              onChange={(e) => setToDate(e.target.value)}
              className="h-11 bg-background text-sm md:h-10"
            />
          </div>
          <div className="col-span-2 flex items-end md:col-span-1">
            <Button
              type="button"
              variant="outline"
              className="h-11 w-full gap-1.5 md:h-10"
              disabled={!hasDates}
              onClick={() => {
                setFromDate("");
                setToDate("");
              }}
            >
              <X className="h-4 w-4" />
              Clear dates
            </Button>
          </div>
        </div>

        <p className="flex items-center gap-1.5 text-[11px] text-muted-foreground">
          <CalendarRange className="h-3.5 w-3.5" />
          {hasDates
            ? "Using your date range."
            : search
              ? "Searching all dates."
              : "Showing the last 90 days. Type an invoice no or buyer name to search all dates."}
        </p>
      </div>

      <div className="flex items-center justify-between gap-2 px-0.5 text-xs text-muted-foreground" aria-live="polite">
        <span>
          {loadingFirst
            ? "Loading invoices…"
            : `${items.length}${result?.truncated ? "+" : ""} invoice(s)${rangeLabel ? ` · ${rangeLabel}` : ""}`}
        </span>
        {searchQuery.isFetching && !loadingFirst ? (
          <span className="flex items-center gap-1">
            <Loader2 className="h-3.5 w-3.5 animate-spin" /> Updating…
          </span>
        ) : null}
      </div>
      {result?.truncated ? (
        <p className="-mt-2 px-0.5 text-[11px] text-muted-foreground">
          Showing the latest {result.limit}. Narrow the search, company or dates to see older ones.
        </p>
      ) : null}

      {searchQuery.isError ? (
        <div className="rounded-xl border border-destructive/40 bg-destructive/5 p-3 text-sm text-destructive" role="alert">
          {searchQuery.error instanceof Error ? searchQuery.error.message : "Failed to load invoices."}
        </div>
      ) : null}

      <section className="space-y-3 md:hidden" aria-label="Invoices">
        {loadingFirst ? (
          Array.from({ length: 5 }).map((_, i) => (
            <div key={i} className="h-36 animate-pulse rounded-2xl border border-border bg-muted/60" />
          ))
        ) : items.length === 0 && !searchQuery.isError ? (
          <div className="rounded-2xl border border-dashed border-border bg-card px-4 py-10 text-center text-sm text-muted-foreground">
            {search ? `No invoices match “${search}”.` : "No invoices in this range."}
          </div>
        ) : (
          items.map((row) => {
            const key = rowKey(row);
            return (
              <InvoiceCard
                key={keyId(key)}
                row={row}
                showCompany={showCompany}
                downloading={downloading === keyId(key)}
                onView={() => setSelected(key)}
                onDownload={() => void download(key)}
              />
            );
          })
        )}
      </section>

      <section
        className="hidden min-h-0 flex-1 overflow-hidden rounded-2xl border border-border bg-card shadow-soft md:flex md:flex-col"
        aria-label="Invoices table"
      >
        <div className="min-h-0 flex-1 overflow-auto">
          <table className="w-full border-separate border-spacing-0 text-sm">
            <thead>
              <tr className="text-left text-xs text-muted-foreground">
                {["Invoice No", "Date", "Type", "Buyer", ...(showCompany ? ["Company"] : []), "Amount", ""].map((h, i) => (
                  <th
                    key={`${h}-${i}`}
                    className={cn(
                      "sticky top-0 z-10 border-b border-border bg-card px-3 py-2 font-medium",
                      h === "Amount" && "text-right",
                    )}
                  >
                    {h}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {loadingFirst ? (
                Array.from({ length: 8 }).map((_, i) => (
                  <tr key={i}>
                    <td colSpan={showCompany ? 7 : 6} className="px-3 py-3">
                      <div className="h-4 animate-pulse rounded bg-muted" />
                    </td>
                  </tr>
                ))
              ) : items.length === 0 ? (
                <tr>
                  <td colSpan={showCompany ? 7 : 6} className="px-3 py-10 text-center text-muted-foreground">
                    {search ? `No invoices match “${search}”.` : "No invoices in this range."}
                  </td>
                </tr>
              ) : (
                items.map((row) => {
                  const key = rowKey(row);
                  return (
                    <tr key={keyId(key)} className="hover:bg-muted/40">
                      <td className="border-b border-border/60 px-3 py-2">
                        <button
                          type="button"
                          className="break-all text-left font-medium text-primary hover:underline"
                          onClick={() => setSelected(key)}
                        >
                          {row.displayNo}
                        </button>
                        {row.cancelled ? (
                          <span className="ml-2 text-[10px] font-semibold uppercase text-destructive">Cancelled</span>
                        ) : null}
                      </td>
                      <td className="whitespace-nowrap border-b border-border/60 px-3 py-2">{formatInvoiceDate(row.invDate)}</td>
                      <td className="border-b border-border/60 px-3 py-2">
                        <InvoiceTypeBadge type={row.type} />
                      </td>
                      <td className="max-w-[18rem] truncate border-b border-border/60 px-3 py-2" title={row.buyerName}>
                        {row.buyerName || "—"}
                      </td>
                      {showCompany ? (
                        <td className="max-w-[14rem] truncate border-b border-border/60 px-3 py-2 text-muted-foreground" title={row.companyName}>
                          {row.companyName}
                        </td>
                      ) : null}
                      <td className="whitespace-nowrap border-b border-border/60 px-3 py-2 text-right font-medium tabular-nums">
                        {formatInvoiceAmount(row.amount, row.currency)}
                      </td>
                      <td className="border-b border-border/60 px-3 py-2">
                        <RowActions
                          row={row}
                          compact
                          downloading={downloading === keyId(key)}
                          onView={() => setSelected(key)}
                          onDownload={() => void download(key)}
                        />
                      </td>
                    </tr>
                  );
                })
              )}
            </tbody>
          </table>
        </div>
      </section>

      <SalesInvoiceDetailDialog
        invoice={selected}
        onOpenChange={(open) => {
          if (!open) setSelected(null);
        }}
        downloading={selected != null && downloading === keyId(selected)}
        onDownload={(key) => void download(key)}
      />
    </div>
  );
}
