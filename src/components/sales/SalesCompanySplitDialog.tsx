import { useEffect, useMemo, useState } from "react";
import { Cell, Pie, PieChart } from "recharts";
import type { SalesCompanySplitItem } from "@/lib/sales-dashboard-types";
import {
  formatCrores,
  formatSalesCurrency,
  formatSalesQuantity,
} from "@/lib/sales-dashboard-api";
import {
  ChartContainer,
  ChartTooltip,
  ChartTooltipContent,
  type ChartConfig,
} from "@/components/ui/chart";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { cn } from "@/lib/utils";

const SPLIT_COLORS = [
  "var(--primary)",
  "var(--success)",
  "var(--warning)",
  "oklch(0.55 0.16 300)",
  "oklch(0.6 0.12 220)",
  "oklch(0.62 0.17 25)",
  "oklch(0.6 0.13 170)",
  "oklch(0.68 0.14 80)",
  "oklch(0.55 0.12 340)",
  "oklch(0.55 0.05 250)",
];
const MAX_SLICES = 8;

type SplitBy = "group" | "company";

interface SplitRow {
  name: string;
  amount: number;
  domestic: number;
  export: number;
  quantity: number;
  share: number;
  color: string;
  members: number;
}

interface SalesCompanySplitDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  items: SalesCompanySplitItem[];
  totalAmount: number;
  totalQuantity: number;
  isPurchase?: boolean;
  includeIntercompany?: boolean;
  periodLabel?: string;
  loading?: boolean;
}

function buildRows(items: SalesCompanySplitItem[], splitBy: SplitBy, total: number): SplitRow[] {
  const map = new Map<
    string,
    { amount: number; domestic: number; export: number; quantity: number; members: Set<string> }
  >();
  for (const item of items) {
    const key = (splitBy === "group" ? item.groupName : item.companyName) || "Unassigned";
    const entry = map.get(key) ?? { amount: 0, domestic: 0, export: 0, quantity: 0, members: new Set<string>() };
    entry.amount += item.amount;
    entry.domestic += item.domesticAmount ?? 0;
    entry.export += item.exportAmount ?? 0;
    entry.quantity += item.quantity;
    entry.members.add(item.companyName);
    map.set(key, entry);
  }
  return Array.from(map.entries())
    .map(([name, v]) => ({
      name,
      amount: v.amount,
      domestic: v.domestic,
      export: v.export,
      quantity: v.quantity,
      share: total !== 0 ? (v.amount / total) * 100 : 0,
      members: v.members.size,
      color: "",
    }))
    .sort((a, b) => b.amount - a.amount)
    .map((row, i) => ({ ...row, color: SPLIT_COLORS[i % SPLIT_COLORS.length] }));
}

export function SalesCompanySplitDialog({
  open,
  onOpenChange,
  items,
  totalAmount,
  totalQuantity,
  isPurchase,
  includeIntercompany,
  periodLabel,
  loading,
}: SalesCompanySplitDialogProps) {
  const groupCount = useMemo(() => new Set(items.map((i) => i.groupName)).size, [items]);
  const companyCount = useMemo(() => new Set(items.map((i) => i.companyName)).size, [items]);
  const canGroup = groupCount > 1 && groupCount < companyCount;
  const [splitBy, setSplitBy] = useState<SplitBy>("group");

  useEffect(() => {
    if (open) setSplitBy(canGroup ? "group" : "company");
  }, [open, canGroup]);

  const effectiveSplit: SplitBy = canGroup ? splitBy : "company";
  const rows = useMemo(
    () => buildRows(items, effectiveSplit, totalAmount),
    [items, effectiveSplit, totalAmount],
  );
  const [activeName, setActiveName] = useState<string | null>(null);

  const pieData = useMemo(() => {
    const positive = rows.filter((r) => r.amount > 0);
    if (positive.length <= MAX_SLICES) {
      return positive.map((r) => ({ name: r.name, value: r.amount, share: r.share, fill: r.color }));
    }
    const head = positive.slice(0, MAX_SLICES - 1);
    const rest = positive.slice(MAX_SLICES - 1);
    const restAmount = rest.reduce((s, r) => s + r.amount, 0);
    return [
      ...head.map((r) => ({ name: r.name, value: r.amount, share: r.share, fill: r.color })),
      {
        name: `Others (${rest.length})`,
        value: restAmount,
        share: totalAmount !== 0 ? (restAmount / totalAmount) * 100 : 0,
        fill: "var(--muted-foreground)",
      },
    ];
  }, [rows, totalAmount]);

  const chartConfig = useMemo(
    () =>
      Object.fromEntries(pieData.map((d) => [d.name, { label: d.name, color: d.fill }])) satisfies ChartConfig,
    [pieData],
  );

  const sumAmount = rows.reduce((s, r) => s + r.amount, 0);
  const sumQuantity = rows.reduce((s, r) => s + r.quantity, 0);
  const sumDomestic = rows.reduce((s, r) => s + r.domestic, 0);
  const sumExport = rows.reduce((s, r) => s + r.export, 0);
  const showDx = !isPurchase && items.some((i) => i.exportAmount != null || i.domesticAmount != null);
  const maxShare = rows.reduce((m, r) => Math.max(m, r.share), 0) || 1;
  const noun = isPurchase ? "Purchase" : "Sales";
  const entityLabel = effectiveSplit === "group" ? "Group company" : "Company";
  const leader = rows[0];

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[min(92dvh,48rem)] gap-3 p-4 sm:max-w-5xl sm:p-6">
        <DialogHeader className="pr-6 text-left">
          <DialogTitle className="text-base sm:text-lg">
            Total {noun} — Group Company Bifurcation
          </DialogTitle>
          <DialogDescription className="text-xs">
            {periodLabel ? `${periodLabel} · ` : ""}
            {includeIntercompany ? "Incl. intercompany" : "Excl. intercompany"} · Same filters as the KPI card
          </DialogDescription>
        </DialogHeader>

        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="text-xs text-muted-foreground">
            <span className="font-semibold text-foreground tabular-nums">{formatSalesCurrency(totalAmount)}</span>
            {" across "}
            <span className="font-medium text-foreground">{rows.length}</span>{" "}
            {effectiveSplit === "group" ? "group companies" : "companies"}
          </div>
          {canGroup && (
            <div
              role="tablist"
              aria-label="Split by"
              className="inline-flex rounded-lg border border-border bg-muted/40 p-0.5 text-xs"
            >
              {(["group", "company"] as const).map((key) => (
                <button
                  key={key}
                  type="button"
                  role="tab"
                  aria-selected={splitBy === key}
                  onClick={() => setSplitBy(key)}
                  className={cn(
                    "cursor-pointer rounded-md px-2.5 py-1 font-medium transition-colors",
                    splitBy === key
                      ? "bg-background text-foreground shadow-sm"
                      : "text-muted-foreground hover:text-foreground",
                  )}
                >
                  {key === "group" ? "By group" : "By unit"}
                </button>
              ))}
            </div>
          )}
        </div>

        {loading && rows.length === 0 ? (
          <div className="flex h-48 items-center justify-center text-sm text-muted-foreground">Loading…</div>
        ) : rows.length === 0 ? (
          <div className="flex h-48 flex-col items-center justify-center gap-1 text-center text-sm text-muted-foreground">
            <span>No company-wise data available.</span>
            <span className="text-xs">If the API was just updated, restart it and refresh.</span>
          </div>
        ) : (
          <div className="grid grid-cols-1 gap-4 md:grid-cols-[minmax(0,5fr)_minmax(0,7fr)]">
            <div className="flex flex-col items-center rounded-xl border border-border bg-card p-3">
              <div className="relative w-full">
                <ChartContainer config={chartConfig} className="mx-auto aspect-square max-h-[240px] w-full">
                  <PieChart>
                    <ChartTooltip
                      content={
                        <ChartTooltipContent
                          hideLabel
                          formatter={(value, name, item) => (
                            <div className="flex w-full max-w-[240px] items-center justify-between gap-3">
                              <span className="truncate text-muted-foreground">{String(name)}</span>
                              <span className="shrink-0 font-medium tabular-nums">
                                {formatCrores(Number(value))}
                                {item?.payload?.share != null ? ` (${Number(item.payload.share).toFixed(1)}%)` : ""}
                              </span>
                            </div>
                          )}
                        />
                      }
                    />
                    <Pie
                      data={pieData}
                      dataKey="value"
                      nameKey="name"
                      innerRadius="58%"
                      outerRadius="88%"
                      paddingAngle={pieData.length > 1 ? 1.5 : 0}
                      strokeWidth={2}
                      onMouseEnter={(_, index) => setActiveName(pieData[index]?.name ?? null)}
                      onMouseLeave={() => setActiveName(null)}
                    >
                      {pieData.map((entry) => (
                        <Cell
                          key={entry.name}
                          fill={entry.fill}
                          opacity={activeName && activeName !== entry.name ? 0.45 : 1}
                          className="cursor-pointer outline-none"
                        />
                      ))}
                    </Pie>
                  </PieChart>
                </ChartContainer>
                <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center text-center">
                  <span className="text-[10px] uppercase tracking-wide text-muted-foreground">Total</span>
                  <span className="text-sm font-semibold tabular-nums sm:text-base">{formatCrores(totalAmount)}</span>
                </div>
              </div>
              <ul className="mt-2 grid w-full grid-cols-1 gap-x-3 gap-y-1 text-xs sm:grid-cols-2">
                {pieData.map((d) => (
                  <li
                    key={d.name}
                    className={cn(
                      "flex min-w-0 items-center gap-1.5 rounded px-1 py-0.5 transition-colors",
                      activeName === d.name && "bg-muted",
                    )}
                    onMouseEnter={() => setActiveName(d.name)}
                    onMouseLeave={() => setActiveName(null)}
                  >
                    <span className="h-2 w-2 shrink-0 rounded-[2px]" style={{ backgroundColor: d.fill }} />
                    <span className="truncate text-muted-foreground" title={d.name}>
                      {d.name}
                    </span>
                    <span className="ml-auto font-medium tabular-nums">{d.share.toFixed(1)}%</span>
                  </li>
                ))}
              </ul>
              {leader && rows.length > 1 && (
                <p className="mt-2 w-full text-center text-[11px] text-muted-foreground">
                  Top contributor: <span className="font-medium text-foreground">{leader.name}</span> (
                  {leader.share.toFixed(1)}%)
                </p>
              )}
            </div>

            <div className="min-w-0 overflow-hidden rounded-xl border border-border">
              <div className="max-h-[22rem] overflow-auto">
                <table className="w-full text-xs sm:text-sm">
                  <thead className="sticky top-0 z-10 bg-muted/80 backdrop-blur">
                    <tr className="text-left text-[11px] uppercase tracking-wide text-muted-foreground">
                      <th className="px-2 py-2 font-medium sm:px-3">#</th>
                      <th className="px-2 py-2 font-medium sm:px-3">{entityLabel}</th>
                      <th className="px-2 py-2 text-right font-medium sm:px-3">{noun} (₹)</th>
                      {showDx && (
                        <>
                          <th className="hidden px-3 py-2 text-right font-medium sm:table-cell">Domestic (₹)</th>
                          <th className="hidden px-3 py-2 text-right font-medium sm:table-cell">Export (₹)</th>
                        </>
                      )}
                      <th className="hidden px-3 py-2 text-right font-medium sm:table-cell">Qty (Kg)</th>
                      <th className="px-2 py-2 text-right font-medium sm:px-3">Share</th>
                    </tr>
                  </thead>
                  <tbody>
                    {rows.map((row, i) => (
                      <tr
                        key={row.name}
                        className={cn(
                          "border-t border-border transition-colors hover:bg-muted/50",
                          activeName === row.name && "bg-muted/60",
                        )}
                        onMouseEnter={() => setActiveName(row.name)}
                        onMouseLeave={() => setActiveName(null)}
                      >
                        <td className="px-2 py-2 align-top tabular-nums text-muted-foreground sm:px-3">{i + 1}</td>
                        <td className="px-2 py-2 align-top sm:px-3">
                          <div className="flex min-w-0 items-start gap-1.5">
                            <span
                              className="mt-1 h-2 w-2 shrink-0 rounded-[2px]"
                              style={{ backgroundColor: row.color }}
                            />
                            <div className="min-w-0">
                              <div className="break-words font-medium leading-snug">{row.name}</div>
                              {effectiveSplit === "group" && row.members > 1 && (
                                <div className="text-[10px] text-muted-foreground">{row.members} units</div>
                              )}
                              <div className="text-[10px] text-muted-foreground tabular-nums sm:hidden">
                                {formatSalesQuantity(row.quantity)}
                              </div>
                            </div>
                          </div>
                        </td>
                        <td className="whitespace-nowrap px-2 py-2 text-right align-top tabular-nums sm:px-3">
                          {formatSalesCurrency(row.amount)}
                          {showDx && (
                            <div className="mt-0.5 space-y-px text-[10px] font-normal text-muted-foreground sm:hidden">
                              <div>Dom {formatSalesCurrency(row.domestic)}</div>
                              <div>Exp {formatSalesCurrency(row.export)}</div>
                            </div>
                          )}
                        </td>
                        {showDx && (
                          <>
                            <td className="hidden whitespace-nowrap px-3 py-2 text-right align-top tabular-nums sm:table-cell">
                              {formatSalesCurrency(row.domestic)}
                            </td>
                            <td className="hidden whitespace-nowrap px-3 py-2 text-right align-top tabular-nums sm:table-cell">
                              {formatSalesCurrency(row.export)}
                            </td>
                          </>
                        )}
                        <td className="hidden whitespace-nowrap px-3 py-2 text-right align-top tabular-nums text-muted-foreground sm:table-cell">
                          {formatSalesQuantity(row.quantity)}
                        </td>
                        <td className="px-2 py-2 text-right align-top sm:px-3">
                          <div className="font-medium tabular-nums">{row.share.toFixed(1)}%</div>
                          <div className="ml-auto mt-1 h-1.5 w-14 overflow-hidden rounded-full bg-muted sm:w-20">
                            <div
                              className="h-full rounded-full"
                              style={{
                                width: `${Math.max(2, (Math.max(0, row.share) / maxShare) * 100)}%`,
                                backgroundColor: row.color,
                              }}
                            />
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot className="sticky bottom-0 bg-muted/80 backdrop-blur">
                    <tr className="border-t-2 border-border font-semibold">
                      <td className="px-2 py-2 sm:px-3" />
                      <td className="px-2 py-2 sm:px-3">
                        Total
                        <div className="text-[10px] font-normal text-muted-foreground tabular-nums sm:hidden">
                          {formatSalesQuantity(sumQuantity || totalQuantity)}
                        </div>
                      </td>
                      <td className="whitespace-nowrap px-2 py-2 text-right tabular-nums sm:px-3">
                        {formatSalesCurrency(sumAmount)}
                        {showDx && (
                          <div className="mt-0.5 space-y-px text-[10px] font-normal text-muted-foreground sm:hidden">
                            <div>Dom {formatSalesCurrency(sumDomestic)}</div>
                            <div>Exp {formatSalesCurrency(sumExport)}</div>
                          </div>
                        )}
                      </td>
                      {showDx && (
                        <>
                          <td className="hidden whitespace-nowrap px-3 py-2 text-right tabular-nums sm:table-cell">
                            {formatSalesCurrency(sumDomestic)}
                          </td>
                          <td className="hidden whitespace-nowrap px-3 py-2 text-right tabular-nums sm:table-cell">
                            {formatSalesCurrency(sumExport)}
                          </td>
                        </>
                      )}
                      <td className="hidden whitespace-nowrap px-3 py-2 text-right tabular-nums sm:table-cell">
                        {formatSalesQuantity(sumQuantity || totalQuantity)}
                      </td>
                      <td className="px-2 py-2 text-right tabular-nums sm:px-3">100%</td>
                    </tr>
                  </tfoot>
                </table>
              </div>
            </div>
          </div>
        )}
      </DialogContent>
    </Dialog>
  );
}
