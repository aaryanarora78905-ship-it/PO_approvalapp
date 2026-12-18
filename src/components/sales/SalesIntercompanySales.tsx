import { useMemo, useState } from "react";
import { ArrowLeftRight, Boxes, LayoutDashboard, List, Loader2, Search, X } from "lucide-react";
import type { IntercompanySalesProductItem } from "@/lib/sales-dashboard-types";
import { formatSalesCurrency, formatSalesQuantity } from "@/lib/sales-dashboard-api";
import { SearchableSelect } from "@/components/SearchableSelect";
import { SalesIntercompanySummaryReport } from "@/components/sales/SalesIntercompanySummaryReport";
import {
  INTERCOMPANY_LABELS,
  isForeignType,
  type IntercompanyMode,
} from "@/components/sales/intercompany-labels";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Table,
  TableBody,
  TableCell,
  TableFooter,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { cn } from "@/lib/utils";

interface SalesIntercompanySalesProps {
  mode?: IntercompanyMode;
  items: IntercompanySalesProductItem[];
  totalQuantity: number;
  totalAmount: number;
  source?: string;
  loading?: boolean;
  error?: string | null;
}

const PAGE_SIZE = 75;
const DEPT_ORDER = ["RM", "SF", "FG"] as const;

type SaleTypeFilter = "all" | "Domestic" | "Export" | "Import";
type DeptFilter = "all" | "RM" | "SF" | "FG";
type ViewMode = "summary" | "detail";

function uniqueSorted(values: string[]) {
  return Array.from(new Set(values.map((v) => v.trim()).filter(Boolean))).sort((a, b) =>
    a.localeCompare(b, undefined, { sensitivity: "base" }),
  );
}

function TypeBadge({ type }: { type: string }) {
  return (
    <span
      className={cn(
        "inline-flex rounded-full px-2 py-0.5 text-[11px] font-semibold tracking-wide",
        isForeignType(type)
          ? "bg-sky-500/15 text-sky-800 dark:bg-sky-400/15 dark:text-sky-200"
          : "bg-amber-500/15 text-amber-900 dark:bg-amber-400/15 dark:text-amber-100",
      )}
    >
      {type || "Domestic"}
    </span>
  );
}

function DeptBadge({ deptt }: { deptt: string }) {
  const code = (deptt || "").toUpperCase();
  const tone =
    code === "RM"
      ? "bg-orange-500/15 text-orange-900 dark:bg-orange-400/15 dark:text-orange-100"
      : code === "SF"
        ? "bg-violet-500/15 text-violet-900 dark:bg-violet-400/15 dark:text-violet-100"
        : code === "FG"
          ? "bg-emerald-500/15 text-emerald-900 dark:bg-emerald-400/15 dark:text-emerald-100"
          : "bg-muted text-muted-foreground";
  return (
    <span className={cn("inline-flex rounded-full px-2 py-0.5 text-[11px] font-semibold", tone)}>
      {code || "—"}
    </span>
  );
}

function rowKey(row: IntercompanySalesProductItem) {
  return `${row.rank}-${row.fromCompany}-${row.toCompany}-${row.saleType}-${row.deptt}-${row.productName}`;
}

function SegmentedFilter<T extends string>({
  label,
  value,
  options,
  onChange,
}: {
  label: string;
  value: T;
  options: { id: T; label: string }[];
  onChange: (next: T) => void;
}) {
  return (
    <fieldset className="min-w-0 space-y-1.5">
      <legend className="text-xs font-medium text-muted-foreground">{label}</legend>
      <div
        className="flex w-full overflow-x-auto rounded-md border border-border bg-background p-0.5"
        role="radiogroup"
        aria-label={label}
      >
        {options.map((opt) => (
          <button
            key={opt.id}
            type="button"
            role="radio"
            aria-checked={value === opt.id}
            onClick={() => onChange(opt.id)}
            className={cn(
              "min-h-10 shrink-0 flex-1 touch-manipulation rounded-sm px-2.5 py-1.5 text-xs font-medium transition-colors",
              value === opt.id
                ? "bg-primary text-primary-foreground"
                : "text-muted-foreground hover:bg-secondary hover:text-foreground",
            )}
          >
            {opt.label}
          </button>
        ))}
      </div>
    </fieldset>
  );
}

function TotalsCard({
  label,
  value,
  hint,
  accent,
}: {
  label: string;
  value: string;
  hint?: string;
  accent: string;
}) {
  return (
    <div className="card-3d overflow-hidden rounded-2xl p-3 sm:p-4">
      <div className={cn("absolute inset-x-0 top-0 h-1.5", accent)} />
      <div className="text-[11px] text-muted-foreground sm:text-xs">{label}</div>
      <div className="mt-1 break-words text-base font-semibold tabular-nums leading-tight sm:text-lg">
        {value}
      </div>
      {hint ? <p className="mt-1 text-[11px] text-muted-foreground">{hint}</p> : null}
    </div>
  );
}

export function SalesIntercompanySales({
  mode = "sales",
  items,
  source,
  loading = false,
  error = null,
}: SalesIntercompanySalesProps) {
  const labels = INTERCOMPANY_LABELS[mode];
  const [fromGroup, setFromGroup] = useState("");
  const [toGroup, setToGroup] = useState("");
  const [fromCompany, setFromCompany] = useState("");
  const [toCompany, setToCompany] = useState("");
  const [saleType, setSaleType] = useState<SaleTypeFilter>("all");
  const [deptt, setDeptt] = useState<DeptFilter>("all");
  const [productQuery, setProductQuery] = useState("");
  const [page, setPage] = useState(0);
  const [view, setView] = useState<ViewMode>("summary");

  const fromGroupOptions = useMemo(
    () => uniqueSorted(items.map((r) => r.fromGroup)).map((v) => ({ value: v, label: v })),
    [items],
  );
  const toGroupOptions = useMemo(
    () => uniqueSorted(items.map((r) => r.toGroup)).map((v) => ({ value: v, label: v })),
    [items],
  );
  const fromOptions = useMemo(
    () =>
      uniqueSorted(
        items.filter((r) => !fromGroup || r.fromGroup === fromGroup).map((r) => r.fromCompany),
      ).map((v) => ({ value: v, label: v })),
    [items, fromGroup],
  );
  const toOptions = useMemo(
    () =>
      uniqueSorted(
        items.filter((r) => !toGroup || r.toGroup === toGroup).map((r) => r.toCompany),
      ).map((v) => ({ value: v, label: v })),
    [items, toGroup],
  );

  const matchesBaseFilters = (row: IntercompanySalesProductItem) => {
    const q = productQuery.trim().toLowerCase();
    if (fromGroup && row.fromGroup !== fromGroup) return false;
    if (toGroup && row.toGroup !== toGroup) return false;
    if (fromCompany && row.fromCompany !== fromCompany) return false;
    if (toCompany && row.toCompany !== toCompany) return false;
    if (saleType !== "all" && row.saleType !== saleType) return false;
    if (q && !(row.productName || "").toLowerCase().includes(q)) return false;
    return true;
  };

  const baseFiltered = useMemo(
    () => items.filter(matchesBaseFilters),
    [items, fromGroup, toGroup, fromCompany, toCompany, saleType, productQuery],
  );

  const filtered = useMemo(
    () =>
      deptt === "all"
        ? baseFiltered
        : baseFiltered.filter((row) => (row.deptt || "").toUpperCase() === deptt),
    [baseFiltered, deptt],
  );

  const totals = useMemo(() => {
    const byDept = { RM: { qty: 0, amt: 0 }, SF: { qty: 0, amt: 0 }, FG: { qty: 0, amt: 0 } };
    let quantity = 0;
    let amount = 0;
    let domesticAmt = 0;
    let exportAmt = 0;
    let domesticQty = 0;
    let exportQty = 0;
    for (const row of filtered) {
      quantity += row.quantity;
      amount += row.amount;
      if (isForeignType(row.saleType)) {
        exportAmt += row.amount;
        exportQty += row.quantity;
      } else {
        domesticAmt += row.amount;
        domesticQty += row.quantity;
      }
    }
    for (const row of baseFiltered) {
      const key = (row.deptt || "").toUpperCase();
      if (key === "RM" || key === "SF" || key === "FG") {
        byDept[key].qty += row.quantity;
        byDept[key].amt += row.amount;
      }
    }
    return { quantity, amount, domesticAmt, exportAmt, domesticQty, exportQty, byDept };
  }, [filtered, baseFiltered]);

  const pageCount = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
  const safePage = Math.min(page, pageCount - 1);
  const pageRows = filtered.slice(safePage * PAGE_SIZE, safePage * PAGE_SIZE + PAGE_SIZE);
  const filtersActive =
    Boolean(fromGroup || toGroup || fromCompany || toCompany || productQuery.trim()) ||
    saleType !== "all" ||
    deptt !== "all";

  function resetFilters() {
    setFromGroup("");
    setToGroup("");
    setFromCompany("");
    setToCompany("");
    setSaleType("all");
    setDeptt("all");
    setProductQuery("");
    setPage(0);
  }

  function patchPageReset<T>(setter: (value: T) => void) {
    return (value: T) => {
      setter(value);
      setPage(0);
    };
  }

  function selectFromGroup(group: string) {
    setFromGroup(group);
    if (group && fromCompany && !items.some((r) => r.fromGroup === group && r.fromCompany === fromCompany))
      setFromCompany("");
    setPage(0);
  }

  function selectToGroup(group: string) {
    setToGroup(group);
    if (group && toCompany && !items.some((r) => r.toGroup === group && r.toCompany === toCompany))
      setToCompany("");
    setPage(0);
  }

  return (
    <div className="space-y-3 sm:space-y-4">
      <div className="grid grid-cols-2 gap-2.5 lg:grid-cols-4 lg:gap-3">
        <TotalsCard
          label="Total amount"
          value={loading && items.length === 0 ? "…" : formatSalesCurrency(totals.amount)}
          hint={`${filtered.length.toLocaleString("en-IN")} matching rows`}
          accent="bg-primary"
        />
        <TotalsCard
          label="Total quantity"
          value={loading && items.length === 0 ? "…" : formatSalesQuantity(totals.quantity)}
          hint="Filtered RM / SF / FG lines"
          accent="bg-success"
        />
        <TotalsCard
          label="Domestic"
          value={loading && items.length === 0 ? "…" : formatSalesCurrency(totals.domesticAmt)}
          hint={formatSalesQuantity(totals.domesticQty)}
          accent="bg-warning"
        />
        <TotalsCard
          label={labels.foreignType}
          value={loading && items.length === 0 ? "…" : formatSalesCurrency(totals.exportAmt)}
          hint={formatSalesQuantity(totals.exportQty)}
          accent="bg-sky-500"
        />
      </div>

      <div className="grid grid-cols-1 gap-2 sm:grid-cols-3">
        {DEPT_ORDER.map((code) => (
          <button
            key={code}
            type="button"
            onClick={() => patchPageReset(setDeptt)(deptt === code ? "all" : code)}
            className={cn(
              "rounded-2xl border px-3 py-3 text-left transition-colors",
              deptt === code
                ? "border-primary bg-primary/10"
                : "border-border bg-card hover:bg-secondary/60",
            )}
          >
            <div className="flex items-center justify-between gap-2">
              <DeptBadge deptt={code} />
              <span className="text-[11px] text-muted-foreground">
                {code === "RM" ? "Raw material" : code === "SF" ? "Semi-finished" : "Finished goods"}
              </span>
            </div>
            <p className="mt-2 text-sm font-semibold tabular-nums">
              {loading && items.length === 0 ? "…" : formatSalesCurrency(totals.byDept[code].amt)}
            </p>
            <p className="text-[11px] tabular-nums text-muted-foreground">
              {formatSalesQuantity(totals.byDept[code].qty)}
            </p>
          </button>
        ))}
      </div>

      <section className="overflow-hidden rounded-2xl border border-border bg-card shadow-soft">
        <header className="border-b border-border px-3 py-3 sm:px-4">
          <div className="flex flex-col gap-2 sm:flex-row sm:items-start sm:justify-between">
            <div className="min-w-0">
              <div className="flex items-center gap-2">
                <span className="inline-flex h-8 w-8 items-center justify-center rounded-xl border border-primary/25 bg-primary/15 text-primary">
                  <ArrowLeftRight className="h-4 w-4" aria-hidden />
                </span>
                <h2 className="text-sm font-semibold sm:text-base">{labels.title}</h2>
              </div>
              <p className="mt-1.5 text-[11px] leading-relaxed text-muted-foreground sm:text-xs">
                {labels.scopeNote}
                {source ? ` · ${source}` : ""}.
              </p>
            </div>
            {filtersActive && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="h-10 shrink-0 touch-manipulation gap-1.5"
                onClick={resetFilters}
              >
                <X className="h-3.5 w-3.5" aria-hidden />
                Clear filters
              </Button>
            )}
          </div>

          <div className="mt-3 grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3">
            <div className="min-w-0 space-y-1.5">
              <Label>{labels.fromGroup}</Label>
              <SearchableSelect
                options={fromGroupOptions}
                value={fromGroup}
                onChange={selectFromGroup}
                placeholder={labels.allFromGroups}
                emptyOptionLabel={labels.allFromGroups}
                searchPlaceholder="Search group…"
                disabled={loading && items.length === 0}
              />
            </div>
            <div className="min-w-0 space-y-1.5">
              <Label>{labels.toGroup}</Label>
              <SearchableSelect
                options={toGroupOptions}
                value={toGroup}
                onChange={selectToGroup}
                placeholder={labels.allToGroups}
                emptyOptionLabel={labels.allToGroups}
                searchPlaceholder="Search group…"
                disabled={loading && items.length === 0}
              />
            </div>
            <div className="min-w-0 space-y-1.5">
              <Label>{labels.fromCompany}</Label>
              <SearchableSelect
                options={fromOptions}
                value={fromCompany}
                onChange={patchPageReset(setFromCompany)}
                placeholder={labels.allFromCompanies}
                emptyOptionLabel={labels.allFromCompanies}
                searchPlaceholder="Search company…"
                disabled={loading && items.length === 0}
              />
            </div>
            <div className="min-w-0 space-y-1.5">
              <Label>{labels.toCompany}</Label>
              <SearchableSelect
                options={toOptions}
                value={toCompany}
                onChange={patchPageReset(setToCompany)}
                placeholder={labels.allToCompanies}
                emptyOptionLabel={labels.allToCompanies}
                searchPlaceholder="Search company…"
                disabled={loading && items.length === 0}
              />
            </div>
            <SegmentedFilter
              label="Type"
              value={saleType}
              onChange={patchPageReset(setSaleType)}
              options={[
                { id: "all", label: "All" },
                { id: "Domestic", label: "Domestic" },
                { id: labels.foreignType, label: labels.foreignType },
              ]}
            />
            <SegmentedFilter
              label="Department"
              value={deptt}
              onChange={patchPageReset(setDeptt)}
              options={[
                { id: "all", label: "All" },
                { id: "RM", label: "RM" },
                { id: "SF", label: "SF" },
                { id: "FG", label: "FG" },
              ]}
            />
          </div>

          <div className="mt-3 min-w-0 space-y-1.5">
            <Label htmlFor="ic-product-search">Product search</Label>
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                id="ic-product-search"
                value={productQuery}
                onChange={(e) => {
                  setProductQuery(e.target.value);
                  setPage(0);
                }}
                placeholder="Search product name…"
                className="h-11 bg-background pl-9 text-sm"
              />
            </div>
          </div>

          <div className="mt-3 flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
            <div
              className="grid w-full grid-cols-2 rounded-xl border border-border bg-muted/40 p-1 sm:w-auto"
              role="tablist"
              aria-label="Intercompany view"
            >
              {(
                [
                  { id: "summary", label: "Summary report", icon: LayoutDashboard },
                  { id: "detail", label: "Detailed lines", icon: List },
                ] as const
              ).map(({ id, label, icon: Icon }) => (
                <button
                  key={id}
                  type="button"
                  role="tab"
                  aria-selected={view === id}
                  onClick={() => setView(id)}
                  className={cn(
                    "inline-flex min-h-10 touch-manipulation items-center justify-center gap-1.5 rounded-lg px-4 text-xs font-semibold transition-colors sm:text-sm",
                    view === id
                      ? "bg-primary text-primary-foreground shadow-sm"
                      : "text-muted-foreground hover:bg-secondary hover:text-foreground",
                  )}
                >
                  <Icon className="h-4 w-4" aria-hidden />
                  {label}
                </button>
              ))}
            </div>
            <p className="text-[11px] text-muted-foreground sm:text-xs">
              {view === "summary"
                ? "Totals reflect the active filters and match the cards above."
                : `${filtered.length.toLocaleString("en-IN")} product lines · ${PAGE_SIZE} per page`}
            </p>
          </div>
        </header>

        {error ? (
          <p className="px-4 py-8 text-sm text-destructive" role="alert">
            {error}
          </p>
        ) : loading && items.length === 0 ? (
          <div className="flex items-center justify-center gap-2 px-4 py-12 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin" aria-hidden />
            Loading {labels.noun}…
          </div>
        ) : filtered.length === 0 ? (
          <div className="flex flex-col items-center gap-2 px-4 py-12 text-center">
            <Boxes className="h-8 w-8 text-muted-foreground/70" aria-hidden />
            <p className="text-sm text-muted-foreground">
              {items.length === 0
                ? labels.emptyText
                : "No rows match the current intercompany filters."}
            </p>
            {filtersActive && items.length > 0 && (
              <Button type="button" variant="outline" size="sm" onClick={resetFilters}>
                Clear filters
              </Button>
            )}
          </div>
        ) : view === "summary" ? (
          <SalesIntercompanySummaryReport
            mode={mode}
            rows={filtered}
            active={{ fromGroup, toGroup, fromCompany, toCompany }}
            onSelectGroupFlow={(from, to) => {
              setFromGroup(from);
              setToGroup(to);
              setFromCompany("");
              setToCompany("");
              setPage(0);
            }}
            onSelectFromGroup={selectFromGroup}
            onSelectToGroup={selectToGroup}
            onSelectPair={(from, to) => {
              setFromCompany(from);
              setToCompany(to);
              setPage(0);
            }}
            onSelectFrom={patchPageReset(setFromCompany)}
            onSelectTo={patchPageReset(setToCompany)}
            onViewDetails={() => setView("detail")}
          />
        ) : (
          <>
            <div className="space-y-2 p-3 sm:hidden">
              {pageRows.map((row) => (
                <article
                  key={rowKey(row)}
                  className="rounded-xl border border-border bg-background/70 p-3 text-sm"
                >
                  <div className="flex items-start justify-between gap-2">
                    <p className="min-w-0 font-medium leading-snug">{row.productName}</p>
                    <div className="flex shrink-0 flex-col items-end gap-1">
                      <TypeBadge type={row.saleType} />
                      <DeptBadge deptt={row.deptt} />
                    </div>
                  </div>
                  <p className="mt-2 text-xs text-muted-foreground">
                    <span className="text-foreground/80">{labels.fromShort}:</span> {row.fromCompany || "—"}
                  </p>
                  <p className="mt-0.5 text-xs text-muted-foreground">
                    <span className="text-foreground/80">{labels.toShort}:</span> {row.toCompany || "—"}
                  </p>
                  <dl className="mt-2 grid grid-cols-2 gap-2 text-xs">
                    <div>
                      <dt className="text-muted-foreground">Quantity</dt>
                      <dd className="font-medium tabular-nums">{formatSalesQuantity(row.quantity)}</dd>
                    </div>
                    <div className="text-right">
                      <dt className="text-muted-foreground">Amount</dt>
                      <dd className="font-medium tabular-nums">{formatSalesCurrency(row.amount)}</dd>
                    </div>
                  </dl>
                </article>
              ))}
            </div>

            <div className="hidden max-h-[min(70vh,36rem)] overflow-auto sm:block">
              <Table>
                <TableHeader>
                  <TableRow className="bg-muted/40 hover:bg-muted/40">
                    <TableHead className="sticky top-0 bg-card">{labels.fromCompany}</TableHead>
                    <TableHead className="sticky top-0 bg-card">{labels.toCompany}</TableHead>
                    <TableHead className="sticky top-0 w-24 bg-card">Type</TableHead>
                    <TableHead className="sticky top-0 w-16 bg-card">Dept</TableHead>
                    <TableHead className="sticky top-0 bg-card">Product</TableHead>
                    <TableHead className="sticky top-0 bg-card text-right">Quantity</TableHead>
                    <TableHead className="sticky top-0 bg-card text-right">Amount</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {pageRows.map((row) => (
                    <TableRow key={rowKey(row)}>
                      <TableCell className="max-w-[11rem] truncate text-xs" title={row.fromCompany}>
                        {row.fromCompany || "—"}
                      </TableCell>
                      <TableCell className="max-w-[11rem] truncate text-xs" title={row.toCompany}>
                        {row.toCompany || "—"}
                      </TableCell>
                      <TableCell>
                        <TypeBadge type={row.saleType} />
                      </TableCell>
                      <TableCell>
                        <DeptBadge deptt={row.deptt} />
                      </TableCell>
                      <TableCell className="max-w-md truncate" title={row.productName}>
                        {row.productName}
                      </TableCell>
                      <TableCell className="text-right tabular-nums text-sm">
                        {formatSalesQuantity(row.quantity)}
                      </TableCell>
                      <TableCell className="text-right text-sm font-medium tabular-nums">
                        {formatSalesCurrency(row.amount)}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
                <TableFooter>
                  <TableRow>
                    <TableCell colSpan={5} className="font-semibold">
                      Filtered total ({filtered.length.toLocaleString("en-IN")} rows)
                    </TableCell>
                    <TableCell className="text-right font-semibold tabular-nums">
                      {formatSalesQuantity(totals.quantity)}
                    </TableCell>
                    <TableCell className="text-right font-semibold tabular-nums">
                      {formatSalesCurrency(totals.amount)}
                    </TableCell>
                  </TableRow>
                </TableFooter>
              </Table>
            </div>

            <div className="flex flex-col gap-2 border-t border-border px-3 py-3 sm:flex-row sm:items-center sm:justify-between sm:px-4">
              <p className="text-[11px] text-muted-foreground sm:text-xs">
                Showing {safePage * PAGE_SIZE + 1}–
                {Math.min(filtered.length, (safePage + 1) * PAGE_SIZE)} of{" "}
                {filtered.length.toLocaleString("en-IN")} · Total{" "}
                {formatSalesQuantity(totals.quantity)} · {formatSalesCurrency(totals.amount)}
              </p>
              <div className="flex gap-2">
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  className="h-10 flex-1 touch-manipulation sm:flex-none"
                  disabled={safePage <= 0}
                  onClick={() => setPage((p) => Math.max(0, p - 1))}
                >
                  Previous
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  className="h-10 flex-1 touch-manipulation sm:flex-none"
                  disabled={safePage >= pageCount - 1}
                  onClick={() => setPage((p) => Math.min(pageCount - 1, p + 1))}
                >
                  Next
                </Button>
              </div>
            </div>
          </>
        )}
      </section>
    </div>
  );
}
