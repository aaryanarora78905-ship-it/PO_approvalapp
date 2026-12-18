import { Fragment, createContext, useContext, useMemo, useState, type ReactNode } from "react";
import {
  AlertTriangle,
  ArrowLeft,
  ArrowRight,
  Building2,
  ChevronDown,
  ChevronRight,
  Factory,
  Grid3x3,
  Layers,
  Network,
  Table2,
} from "lucide-react";
import type { IntercompanySalesProductItem } from "@/lib/sales-dashboard-types";
import { formatSalesCurrency, formatSalesQuantity } from "@/lib/sales-dashboard-api";
import { Button } from "@/components/ui/button";
import {
  INTERCOMPANY_LABELS,
  isForeignType,
  type IntercompanyMode,
} from "@/components/sales/intercompany-labels";
import { cn } from "@/lib/utils";

const LabelsContext = createContext(INTERCOMPANY_LABELS.sales);

const DEPTS = ["RM", "SF", "FG"] as const;
type Dept = (typeof DEPTS)[number];
type Level = "group" | "company";
const PAIR_PREVIEW = 12;
const ROLLUP_PREVIEW = 10;
export const IC_UNMAPPED_GROUP = "Unmapped";

const DEPT_BAR: Record<Dept, string> = {
  RM: "bg-orange-500 dark:bg-orange-400",
  SF: "bg-violet-500 dark:bg-violet-400",
  FG: "bg-emerald-500 dark:bg-emerald-400",
};

interface Bucket {
  qty: number;
  amt: number;
  lines: number;
  dept: Record<Dept, number>;
  domestic: number;
  export: number;
}

interface Flow {
  from: string;
  to: string;
  bucket: Bucket;
}

type RowKey = (row: IntercompanySalesProductItem) => string;

const byCompany = { from: (r) => r.fromCompany, to: (r) => r.toCompany } satisfies Record<
  string,
  RowKey
>;
const byGroup = { from: (r) => r.fromGroup, to: (r) => r.toGroup } satisfies Record<string, RowKey>;

function emptyBucket(): Bucket {
  return { qty: 0, amt: 0, lines: 0, dept: { RM: 0, SF: 0, FG: 0 }, domestic: 0, export: 0 };
}

function addRow(bucket: Bucket, row: IntercompanySalesProductItem) {
  bucket.qty += row.quantity;
  bucket.amt += row.amount;
  bucket.lines += 1;
  const code = (row.deptt || "").toUpperCase();
  if (code === "RM" || code === "SF" || code === "FG") bucket.dept[code] += row.amount;
  if (isForeignType(row.saleType)) bucket.export += row.amount;
  else bucket.domestic += row.amount;
}

function aggregateFlows(rows: IntercompanySalesProductItem[], from: RowKey, to: RowKey): Flow[] {
  const map = new Map<string, Flow>();
  for (const row of rows) {
    const f = from(row);
    const t = to(row);
    const key = `${f}\u0000${t}`;
    let flow = map.get(key);
    if (!flow) {
      flow = { from: f, to: t, bucket: emptyBucket() };
      map.set(key, flow);
    }
    addRow(flow.bucket, row);
  }
  return Array.from(map.values()).sort((a, b) => b.bucket.amt - a.bucket.amt);
}

function aggregateBy(rows: IntercompanySalesProductItem[], key: RowKey): [string, Bucket][] {
  const map = new Map<string, Bucket>();
  for (const row of rows) {
    const k = key(row);
    let bucket = map.get(k);
    if (!bucket) {
      bucket = emptyBucket();
      map.set(k, bucket);
    }
    addRow(bucket, row);
  }
  return Array.from(map.entries()).sort((a, b) => b[1].amt - a[1].amt);
}

function sharePct(part: number, total: number) {
  return total > 0 ? (part / total) * 100 : 0;
}

function formatPct(value: number) {
  return `${value.toFixed(value >= 10 || value === 0 ? 1 : 2)}%`;
}

function ShareBar({ value, className }: { value: number; className?: string }) {
  return (
    <div className={cn("h-1.5 w-full overflow-hidden rounded-full bg-muted", className)}>
      <div
        className="h-full rounded-full bg-primary"
        style={{ width: `${Math.min(100, Math.max(0, value))}%` }}
      />
    </div>
  );
}

function DeptSplitBar({ bucket }: { bucket: Bucket }) {
  const total = bucket.dept.RM + bucket.dept.SF + bucket.dept.FG;
  if (total <= 0) return <div className="h-1.5 w-full rounded-full bg-muted" />;
  return (
    <div
      className="flex h-1.5 w-full overflow-hidden rounded-full bg-muted"
      title={DEPTS.map((d) => `${d} ${formatPct(sharePct(bucket.dept[d], total))}`).join(" · ")}
    >
      {DEPTS.map((d) =>
        bucket.dept[d] > 0 ? (
          <div
            key={d}
            className={DEPT_BAR[d]}
            style={{ width: `${(bucket.dept[d] / total) * 100}%` }}
          />
        ) : null,
      )}
    </div>
  );
}

function DeptLegend() {
  return (
    <div className="flex flex-wrap items-center gap-3 text-[11px] text-muted-foreground">
      {DEPTS.map((d) => (
        <span key={d} className="inline-flex items-center gap-1.5">
          <span className={cn("h-2 w-2 rounded-full", DEPT_BAR[d])} />
          {d}
        </span>
      ))}
    </div>
  );
}

function SameGroupBadge() {
  return (
    <span className="inline-flex shrink-0 rounded-full border border-primary/30 bg-primary/10 px-1.5 py-px text-[10px] font-semibold uppercase tracking-wide text-primary">
      Same group
    </span>
  );
}

function ReportCard({
  icon,
  title,
  subtitle,
  action,
  children,
}: {
  icon: ReactNode;
  title: string;
  subtitle?: string;
  action?: ReactNode;
  children: ReactNode;
}) {
  return (
    <section className="min-w-0 overflow-hidden rounded-2xl border border-border bg-background/60">
      <header className="flex flex-wrap items-start justify-between gap-2 border-b border-border bg-muted/30 px-3 py-2.5 sm:px-4">
        <div className="flex min-w-0 items-center gap-2">
          <span className="inline-flex h-7 w-7 shrink-0 items-center justify-center rounded-lg border border-primary/25 bg-primary/15 text-primary">
            {icon}
          </span>
          <div className="min-w-0">
            <h3 className="text-sm font-semibold leading-tight">{title}</h3>
            {subtitle ? <p className="text-[11px] text-muted-foreground">{subtitle}</p> : null}
          </div>
        </div>
        {action}
      </header>
      {children}
    </section>
  );
}

function amountCell(value: number) {
  return value > 0 ? (
    formatSalesCurrency(value)
  ) : (
    <span className="text-muted-foreground/60">—</span>
  );
}

const TH =
  "px-3 py-2 text-left text-[11px] font-semibold uppercase tracking-wide text-muted-foreground";
const TD = "whitespace-nowrap px-3 py-2 align-middle";

function RollupList({
  title,
  icon,
  noun,
  rows,
  total,
  active,
  onSelect,
}: {
  title: string;
  icon: ReactNode;
  noun: [string, string];
  rows: [string, Bucket][];
  total: number;
  active: string;
  onSelect: (name: string) => void;
}) {
  const [showAll, setShowAll] = useState(false);
  const visible = showAll ? rows : rows.slice(0, ROLLUP_PREVIEW);
  return (
    <ReportCard
      icon={icon}
      title={title}
      subtitle={`${rows.length} ${rows.length === 1 ? noun[0] : noun[1]} · click to filter`}
      action={<DeptLegend />}
    >
      <ul className="divide-y divide-border">
        {visible.map(([name, b]) => {
          const share = sharePct(b.amt, total);
          const isActive = active === name;
          return (
            <li key={name}>
              <button
                type="button"
                onClick={() => onSelect(isActive ? "" : name)}
                className={cn(
                  "w-full touch-manipulation px-3 py-2.5 text-left transition-colors sm:px-4",
                  isActive ? "bg-primary/10" : "hover:bg-secondary/60",
                )}
                aria-pressed={isActive}
              >
                <div className="flex items-start justify-between gap-3">
                  <p
                    className={cn(
                      "min-w-0 truncate text-sm font-medium",
                      name === IC_UNMAPPED_GROUP && "text-amber-700 dark:text-amber-300",
                    )}
                    title={name}
                  >
                    {name || "—"}
                  </p>
                  <p className="shrink-0 text-sm font-semibold tabular-nums">
                    {formatSalesCurrency(b.amt)}
                  </p>
                </div>
                <div className="mt-1 flex items-center justify-between gap-3 text-[11px] text-muted-foreground">
                  <span className="tabular-nums">
                    {formatSalesQuantity(b.qty)} · {b.lines.toLocaleString("en-IN")} lines
                  </span>
                  <span className="font-semibold tabular-nums text-primary">
                    {formatPct(share)}
                  </span>
                </div>
                <div className="mt-1.5 grid grid-cols-[1fr_auto] items-center gap-2">
                  <DeptSplitBar bucket={b} />
                  <span className="hidden text-[10px] tabular-nums text-muted-foreground sm:inline">
                    {DEPTS.map((d) => `${d} ${formatPct(sharePct(b.dept[d], b.amt))}`).join(" · ")}
                  </span>
                </div>
              </button>
            </li>
          );
        })}
      </ul>
      {rows.length > ROLLUP_PREVIEW && (
        <div className="border-t border-border px-3 py-2 sm:px-4">
          <Button
            type="button"
            variant="ghost"
            size="sm"
            className="h-9 w-full"
            onClick={() => setShowAll((v) => !v)}
          >
            {showAll ? `Show top ${noun[1]}` : `Show all ${rows.length} ${noun[1]}`}
          </Button>
        </div>
      )}
    </ReportCard>
  );
}

function FlowName({ flow, sameGroup }: { flow: Flow; sameGroup?: boolean }) {
  const labels = useContext(LabelsContext);
  const Arrow = labels.direction === "in" ? ArrowLeft : ArrowRight;
  return (
    <>
      <p className="flex min-w-0 items-center gap-1.5 text-xs font-semibold">
        <span className="truncate" title={flow.from}>
          {flow.from || "—"}
        </span>
        {sameGroup ? <SameGroupBadge /> : null}
      </p>
      <p
        className="mt-0.5 flex min-w-0 items-center gap-1 text-xs text-muted-foreground"
        title={`${labels.connector} ${flow.to}`}
      >
        <Arrow className="h-3 w-3 shrink-0 text-primary" aria-label={labels.connector} />
        <span
          className={cn(
            "truncate",
            flow.to === IC_UNMAPPED_GROUP && "font-medium text-amber-700 dark:text-amber-300",
          )}
          title={flow.to}
        >
          {flow.to || "—"}
        </span>
      </p>
    </>
  );
}

/** Company pairs inside one group-to-group flow. */
function GroupFlowDrill({
  flow,
  rows,
  activeFrom,
  activeTo,
  onSelectPair,
  onFilterGroupFlow,
}: {
  flow: Flow;
  rows: IntercompanySalesProductItem[];
  activeFrom: string;
  activeTo: string;
  onSelectPair: (from: string, to: string) => void;
  onFilterGroupFlow: () => void;
}) {
  const pairs = useMemo(
    () =>
      aggregateFlows(
        rows.filter((r) => r.fromGroup === flow.from && r.toGroup === flow.to),
        byCompany.from,
        byCompany.to,
      ),
    [rows, flow.from, flow.to],
  );
  return (
    <div className="space-y-2 border-l-2 border-primary/40 bg-muted/20 px-3 py-3 sm:px-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground">
          {pairs.length} company {pairs.length === 1 ? "pair" : "pairs"} in this group flow
        </p>
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="h-8"
          onClick={onFilterGroupFlow}
        >
          Filter to this group flow
        </Button>
      </div>
      <ul className="divide-y divide-border overflow-hidden rounded-xl border border-border bg-card">
        {pairs.map((p) => {
          const isActive = activeFrom === p.from && activeTo === p.to;
          const share = sharePct(p.bucket.amt, flow.bucket.amt);
          return (
            <li key={`${p.from}-${p.to}`}>
              <button
                type="button"
                onClick={() => (isActive ? onSelectPair("", "") : onSelectPair(p.from, p.to))}
                className={cn(
                  "grid w-full touch-manipulation grid-cols-1 gap-1 px-3 py-2 text-left transition-colors sm:grid-cols-[minmax(0,1fr)_auto_auto_7rem] sm:items-center sm:gap-4",
                  isActive ? "bg-primary/10" : "hover:bg-secondary/60",
                )}
                title="Click to filter by this company pair"
              >
                <div className="min-w-0">
                  <FlowName flow={p} />
                </div>
                <span className="text-xs tabular-nums text-muted-foreground">
                  {formatSalesQuantity(p.bucket.qty)}
                </span>
                <span className="text-sm font-semibold tabular-nums">
                  {formatSalesCurrency(p.bucket.amt)}
                </span>
                <span className="flex items-center gap-2">
                  <ShareBar value={share} />
                  <span className="w-11 shrink-0 text-right text-[11px] font-semibold tabular-nums text-primary">
                    {formatPct(share)}
                  </span>
                </span>
              </button>
            </li>
          );
        })}
      </ul>
    </div>
  );
}

function FlowTable({
  level,
  flows,
  grand,
  rows,
  activeFrom,
  activeTo,
  activePairFrom,
  activePairTo,
  onSelectFlow,
  onSelectPair,
  onViewDetails,
}: {
  level: Level;
  flows: Flow[];
  grand: Bucket;
  rows: IntercompanySalesProductItem[];
  activeFrom: string;
  activeTo: string;
  activePairFrom: string;
  activePairTo: string;
  onSelectFlow: (from: string, to: string) => void;
  onSelectPair: (from: string, to: string) => void;
  onViewDetails: () => void;
}) {
  const labels = useContext(LabelsContext);
  const [showAll, setShowAll] = useState(false);
  const [expanded, setExpanded] = useState<string | null>(null);
  const visible = showAll ? flows : flows.slice(0, PAIR_PREVIEW);
  const isGroup = level === "group";
  const unit = isGroup ? ["group flow", "group flows"] : ["flow", "flows"];
  const flowKey = (f: Flow) => `${f.from}\u0000${f.to}`;

  function activate(f: Flow) {
    if (isGroup) {
      setExpanded((cur) => (cur === flowKey(f) ? null : flowKey(f)));
      return;
    }
    const isActive = activeFrom === f.from && activeTo === f.to;
    onSelectFlow(isActive ? "" : f.from, isActive ? "" : f.to);
  }

  function drill(f: Flow) {
    return (
      <GroupFlowDrill
        flow={f}
        rows={rows}
        activeFrom={activePairFrom}
        activeTo={activePairTo}
        onSelectPair={onSelectPair}
        onFilterGroupFlow={() => onSelectFlow(f.from, f.to)}
      />
    );
  }

  return (
    <ReportCard
      icon={<Network className="h-3.5 w-3.5" aria-hidden />}
      title={isGroup ? "Group-to-group summary" : "Company-to-company summary"}
      subtitle={`${flows.length} ${flows.length === 1 ? unit[0] : unit[1]} · ${
        isGroup ? "click a flow to see its company pairs" : "click a flow to filter"
      }`}
      action={
        <Button type="button" variant="outline" size="sm" className="h-8" onClick={onViewDetails}>
          View detailed lines
        </Button>
      }
    >
      <div className="divide-y divide-border md:hidden">
        {visible.map((f) => {
          const key = flowKey(f);
          const isActive = isGroup ? expanded === key : activeFrom === f.from && activeTo === f.to;
          const share = sharePct(f.bucket.amt, grand.amt);
          return (
            <div key={key}>
              <button
                type="button"
                onClick={() => activate(f)}
                aria-expanded={isGroup ? isActive : undefined}
                className={cn(
                  "w-full touch-manipulation px-3 py-3 text-left transition-colors",
                  isActive ? "bg-primary/10" : "hover:bg-secondary/60",
                )}
              >
                <div className="flex items-start gap-2">
                  {isGroup ? (
                    <ChevronRight
                      className={cn(
                        "mt-0.5 h-4 w-4 shrink-0 text-muted-foreground transition-transform",
                        isActive && "rotate-90",
                      )}
                      aria-hidden
                    />
                  ) : null}
                  <div className="min-w-0 flex-1">
                    <FlowName flow={f} sameGroup={isGroup && f.from === f.to} />
                  </div>
                </div>
                <div className="mt-1.5 flex items-center justify-between text-xs">
                  <span className="tabular-nums text-muted-foreground">
                    {formatSalesQuantity(f.bucket.qty)}
                  </span>
                  <span className="font-semibold tabular-nums">
                    {formatSalesCurrency(f.bucket.amt)}
                  </span>
                </div>
                <div className="mt-1.5 flex items-center gap-2">
                  <ShareBar value={share} />
                  <span className="w-12 shrink-0 text-right text-[11px] font-semibold tabular-nums text-primary">
                    {formatPct(share)}
                  </span>
                </div>
                <p className="mt-1 text-[11px] tabular-nums text-muted-foreground">
                  {DEPTS.map(
                    (d) =>
                      `${d} ${f.bucket.dept[d] > 0 ? formatSalesCurrency(f.bucket.dept[d]) : "—"}`,
                  ).join(" · ")}
                </p>
              </button>
              {isGroup && isActive ? drill(f) : null}
            </div>
          );
        })}
        <div className="flex items-center justify-between bg-primary/10 px-3 py-3 text-sm font-semibold">
          <span>Grand total</span>
          <span className="tabular-nums">{formatSalesCurrency(grand.amt)}</span>
        </div>
      </div>

      <div className="hidden overflow-x-auto md:block">
        <table className="w-full min-w-[56rem] text-sm">
          <thead className="bg-muted/40">
            <tr>
              <th className={TH}>{isGroup ? labels.flowGroupColumn : labels.flowCompanyColumn}</th>
              {DEPTS.map((d) => (
                <th key={d} className={cn(TH, "text-right")}>
                  {d}
                </th>
              ))}
              <th className={cn(TH, "text-right")}>Domestic</th>
              <th className={cn(TH, "text-right")}>{labels.foreignType}</th>
              <th className={cn(TH, "text-right")}>Quantity</th>
              <th className={cn(TH, "text-right")}>Amount</th>
              <th className={cn(TH, "w-36")}>Share</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-border">
            {visible.map((f) => {
              const key = flowKey(f);
              const isActive = isGroup
                ? expanded === key
                : activeFrom === f.from && activeTo === f.to;
              const share = sharePct(f.bucket.amt, grand.amt);
              return (
                <Fragment key={key}>
                  <tr
                    onClick={() => activate(f)}
                    aria-expanded={isGroup ? isActive : undefined}
                    className={cn(
                      "cursor-pointer transition-colors",
                      isActive ? "bg-primary/10" : "hover:bg-secondary/60",
                    )}
                    title={
                      isGroup
                        ? "Click to see the company pairs in this group flow"
                        : "Click to filter by this company pair"
                    }
                  >
                    <td className={cn(TD, "min-w-[15rem] max-w-[24rem]")}>
                      <div className="flex min-w-0 items-start gap-1.5">
                        {isGroup ? (
                          <ChevronDown
                            className={cn(
                              "mt-0.5 h-4 w-4 shrink-0 text-muted-foreground transition-transform",
                              !isActive && "-rotate-90",
                            )}
                            aria-hidden
                          />
                        ) : null}
                        <div className="min-w-0 flex-1">
                          <FlowName flow={f} sameGroup={isGroup && f.from === f.to} />
                        </div>
                      </div>
                    </td>
                    {DEPTS.map((d) => (
                      <td key={d} className={cn(TD, "text-right text-xs tabular-nums")}>
                        {amountCell(f.bucket.dept[d])}
                      </td>
                    ))}
                    <td className={cn(TD, "text-right text-xs tabular-nums")}>
                      {amountCell(f.bucket.domestic)}
                    </td>
                    <td className={cn(TD, "text-right text-xs tabular-nums")}>
                      {amountCell(f.bucket.export)}
                    </td>
                    <td className={cn(TD, "text-right text-xs tabular-nums")}>
                      {formatSalesQuantity(f.bucket.qty)}
                    </td>
                    <td className={cn(TD, "text-right font-semibold tabular-nums")}>
                      {formatSalesCurrency(f.bucket.amt)}
                    </td>
                    <td className={TD}>
                      <div className="flex items-center gap-2">
                        <ShareBar value={share} />
                        <span className="w-12 shrink-0 text-right text-[11px] font-semibold tabular-nums text-primary">
                          {formatPct(share)}
                        </span>
                      </div>
                    </td>
                  </tr>
                  {isGroup && isActive ? (
                    <tr>
                      <td colSpan={9} className="p-0">
                        {drill(f)}
                      </td>
                    </tr>
                  ) : null}
                </Fragment>
              );
            })}
          </tbody>
          <tfoot>
            <tr className="border-t-2 border-primary/30 bg-primary/10 font-semibold">
              <td className={TD}>Grand total</td>
              {DEPTS.map((d) => (
                <td key={d} className={cn(TD, "text-right text-xs tabular-nums")}>
                  {amountCell(grand.dept[d])}
                </td>
              ))}
              <td className={cn(TD, "text-right text-xs tabular-nums")}>
                {amountCell(grand.domestic)}
              </td>
              <td className={cn(TD, "text-right text-xs tabular-nums")}>
                {amountCell(grand.export)}
              </td>
              <td className={cn(TD, "text-right text-xs tabular-nums")}>
                {formatSalesQuantity(grand.qty)}
              </td>
              <td className={cn(TD, "text-right tabular-nums")}>
                {formatSalesCurrency(grand.amt)}
              </td>
              <td className={cn(TD, "text-[11px] tabular-nums text-primary")}>100%</td>
            </tr>
          </tfoot>
        </table>
      </div>
      {flows.length > PAIR_PREVIEW && (
        <div className="border-t border-border px-3 py-2 sm:px-4">
          <Button
            type="button"
            variant="ghost"
            size="sm"
            className="h-9 w-full"
            onClick={() => setShowAll((v) => !v)}
          >
            {showAll
              ? `Show top ${PAIR_PREVIEW} ${unit[1]}`
              : `Show all ${flows.length} ${unit[1]}`}
          </Button>
        </div>
      )}
    </ReportCard>
  );
}

/** Sellers as rows, buyers as columns. Desktop only; the flow cards cover mobile. */
function GroupMatrix({
  flows,
  sellers,
  buyers,
  grand,
  onSelectFlow,
}: {
  flows: Flow[];
  sellers: [string, Bucket][];
  buyers: [string, Bucket][];
  grand: Bucket;
  onSelectFlow: (from: string, to: string) => void;
}) {
  const labels = useContext(LabelsContext);
  const cell = new Map(flows.map((f) => [`${f.from}\u0000${f.to}`, f.bucket.amt]));
  const max = flows.reduce((m, f) => Math.max(m, f.bucket.amt), 0);
  return (
    <div className="hidden md:block">
      <ReportCard
        icon={<Table2 className="h-3.5 w-3.5" aria-hidden />}
        title="Group × group matrix"
        subtitle={`${labels.matrixSubtitle} · same-group cells outlined · click a cell to filter`}
      >
        <div className="overflow-x-auto">
          <table className="w-full text-xs">
            <thead className="bg-muted/40">
              <tr>
                <th className={cn(TH, "sticky left-0 z-10 bg-muted")}>{labels.matrixCorner}</th>
                {buyers.map(([b]) => (
                  <th
                    key={b}
                    className={cn(
                      TH,
                      "min-w-[7.5rem] max-w-[9rem] whitespace-normal text-right normal-case leading-tight",
                      b === IC_UNMAPPED_GROUP && "text-amber-700 dark:text-amber-300",
                    )}
                    title={b}
                  >
                    {b}
                  </th>
                ))}
                <th className={cn(TH, "border-l border-border text-right")}>
                  {labels.matrixRowTotal}
                </th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border">
              {sellers.map(([s, sb]) => (
                <tr key={s}>
                  <th
                    scope="row"
                    className="sticky left-0 z-10 max-w-[12rem] truncate bg-card px-3 py-2 text-left font-semibold"
                    title={s}
                  >
                    {s}
                  </th>
                  {buyers.map(([b]) => {
                    const amt = cell.get(`${s}\u0000${b}`) ?? 0;
                    const intensity = max > 0 ? amt / max : 0;
                    return (
                      <td key={b} className="p-1 text-right">
                        {amt > 0 ? (
                          <button
                            type="button"
                            onClick={() => onSelectFlow(s, b)}
                            className={cn(
                              "w-full rounded-md px-2 py-1.5 text-right tabular-nums transition-colors hover:ring-2 hover:ring-primary/50",
                              s === b && "ring-1 ring-primary/60",
                              intensity > 0.5 && "font-semibold",
                            )}
                            style={{
                              backgroundColor: `color-mix(in oklch, var(--primary) ${Math.round(6 + intensity * 34)}%, transparent)`,
                            }}
                            title={`${s} ${labels.connector} ${b}: ${formatSalesCurrency(amt)} (${formatPct(sharePct(amt, grand.amt))})`}
                          >
                            {formatSalesCurrency(amt)}
                          </button>
                        ) : (
                          <span
                            className={cn(
                              "block rounded-md px-2 py-1.5 text-muted-foreground/50",
                              s === b && "ring-1 ring-dashed ring-border",
                            )}
                          >
                            —
                          </span>
                        )}
                      </td>
                    );
                  })}
                  <td className="whitespace-nowrap border-l border-border px-3 py-2 text-right font-semibold tabular-nums">
                    {formatSalesCurrency(sb.amt)}
                  </td>
                </tr>
              ))}
            </tbody>
            <tfoot>
              <tr className="border-t-2 border-primary/30 bg-primary/10 font-semibold">
                <th scope="row" className="sticky left-0 z-10 bg-card px-3 py-2 text-left">
                  {labels.matrixColumnTotal}
                </th>
                {buyers.map(([b, bb]) => (
                  <td key={b} className="whitespace-nowrap px-3 py-2 text-right tabular-nums">
                    {formatSalesCurrency(bb.amt)}
                  </td>
                ))}
                <td className="whitespace-nowrap border-l border-border px-3 py-2 text-right tabular-nums">
                  {formatSalesCurrency(grand.amt)}
                </td>
              </tr>
            </tfoot>
          </table>
        </div>
      </ReportCard>
    </div>
  );
}

export interface IntercompanySummarySelection {
  fromGroup: string;
  toGroup: string;
  fromCompany: string;
  toCompany: string;
}

export function SalesIntercompanySummaryReport({
  mode = "sales",
  rows,
  active,
  onSelectGroupFlow,
  onSelectFromGroup,
  onSelectToGroup,
  onSelectPair,
  onSelectFrom,
  onSelectTo,
  onViewDetails,
}: {
  mode?: IntercompanyMode;
  rows: IntercompanySalesProductItem[];
  active: IntercompanySummarySelection;
  onSelectGroupFlow: (from: string, to: string) => void;
  onSelectFromGroup: (group: string) => void;
  onSelectToGroup: (group: string) => void;
  onSelectPair: (from: string, to: string) => void;
  onSelectFrom: (company: string) => void;
  onSelectTo: (company: string) => void;
  onViewDetails: () => void;
}) {
  const labels = INTERCOMPANY_LABELS[mode];
  const [level, setLevel] = useState<Level>("group");

  const report = useMemo(() => {
    const grand = emptyBucket();
    const products = new Set<string>();
    const matrix: Record<
      Dept | "Other",
      { dom: { qty: number; amt: number }; exp: { qty: number; amt: number } }
    > = {
      RM: { dom: { qty: 0, amt: 0 }, exp: { qty: 0, amt: 0 } },
      SF: { dom: { qty: 0, amt: 0 }, exp: { qty: 0, amt: 0 } },
      FG: { dom: { qty: 0, amt: 0 }, exp: { qty: 0, amt: 0 } },
      Other: { dom: { qty: 0, amt: 0 }, exp: { qty: 0, amt: 0 } },
    };
    const unmapped = new Map<string, number>();
    let sameGroupAmt = 0;

    for (const row of rows) {
      addRow(grand, row);
      products.add(row.productName);
      if (row.fromGroup === row.toGroup) sameGroupAmt += row.amount;
      if (row.toGroup === IC_UNMAPPED_GROUP)
        unmapped.set(row.toCompany, (unmapped.get(row.toCompany) ?? 0) + row.amount);
      const code = (row.deptt || "").toUpperCase();
      const deptKey: Dept | "Other" =
        code === "RM" || code === "SF" || code === "FG" ? code : "Other";
      const cell = isForeignType(row.saleType) ? matrix[deptKey].exp : matrix[deptKey].dom;
      cell.qty += row.quantity;
      cell.amt += row.amount;
    }

    return {
      grand,
      productCount: products.size,
      matrix,
      sameGroupAmt,
      unmapped: Array.from(unmapped.entries()).sort((a, b) => b[1] - a[1]),
      groupFlows: aggregateFlows(rows, byGroup.from, byGroup.to),
      groupSellers: aggregateBy(rows, byGroup.from),
      groupBuyers: aggregateBy(rows, byGroup.to),
      companyFlows: aggregateFlows(rows, byCompany.from, byCompany.to),
      companySellers: aggregateBy(rows, byCompany.from),
      companyBuyers: aggregateBy(rows, byCompany.to),
    };
  }, [rows]);

  const { grand, productCount, matrix, sameGroupAmt, unmapped, groupFlows, companyFlows } = report;
  const isGroup = level === "group";
  const topFlow = isGroup ? groupFlows[0] : companyFlows[0];
  const groupCount = new Set([
    ...report.groupSellers.map(([g]) => g),
    ...report.groupBuyers.map(([g]) => g),
  ]).size;
  const matrixRows: (Dept | "Other")[] = [
    ...DEPTS,
    ...(matrix.Other.dom.amt || matrix.Other.exp.amt || matrix.Other.dom.qty || matrix.Other.exp.qty
      ? (["Other"] as const)
      : []),
  ];
  const domTotal = matrixRows.reduce(
    (acc, d) => ({ qty: acc.qty + matrix[d].dom.qty, amt: acc.amt + matrix[d].dom.amt }),
    { qty: 0, amt: 0 },
  );
  const expTotal = matrixRows.reduce(
    (acc, d) => ({ qty: acc.qty + matrix[d].exp.qty, amt: acc.amt + matrix[d].exp.amt }),
    { qty: 0, amt: 0 },
  );

  const highlights = [
    { label: "Groups", value: groupCount.toLocaleString("en-IN") },
    { label: "Group flows", value: groupFlows.length.toLocaleString("en-IN") },
    { label: "Company pairs", value: companyFlows.length.toLocaleString("en-IN") },
    { label: "Same-group share", value: formatPct(sharePct(sameGroupAmt, grand.amt)) },
    { label: "Products", value: productCount.toLocaleString("en-IN") },
    {
      label: "Avg rate",
      value:
        grand.qty > 0
          ? `₹${(grand.amt / grand.qty).toLocaleString("en-IN", { maximumFractionDigits: 2 })}/Kg`
          : "—",
    },
  ];

  return (
    <LabelsContext.Provider value={labels}>
      <div className="space-y-3 p-3 sm:space-y-4 sm:p-4">
        <div className="rounded-2xl border border-primary/25 bg-gradient-to-br from-primary/10 via-background to-background p-3 sm:p-4">
          <div className="flex flex-col gap-3 xl:flex-row xl:items-center xl:justify-between">
            <div className="min-w-0">
              <p className="text-[11px] font-semibold uppercase tracking-wider text-primary">
                Overall summary
              </p>
              <p className="mt-1 text-xl font-semibold tabular-nums sm:text-2xl">
                {formatSalesCurrency(grand.amt)}
              </p>
              <p className="text-xs text-muted-foreground tabular-nums">
                {formatSalesQuantity(grand.qty)} across {grand.lines.toLocaleString("en-IN")} lines
                {topFlow ? (
                  <>
                    {isGroup ? " · Top group flow " : " · Top flow "}
                    <span className="font-medium text-foreground">
                      {topFlow.from} {labels.direction === "in" ? "←" : "→"} {topFlow.to}
                    </span>{" "}
                    ({formatPct(sharePct(topFlow.bucket.amt, grand.amt))})
                  </>
                ) : null}
              </p>
            </div>
            <dl className="grid grid-cols-2 gap-2 sm:grid-cols-3 lg:grid-cols-6 xl:min-w-[40rem]">
              {highlights.map((h) => (
                <div
                  key={h.label}
                  className="rounded-xl border border-border bg-card/80 px-2.5 py-2"
                >
                  <dt className="text-[10px] uppercase tracking-wide text-muted-foreground">
                    {h.label}
                  </dt>
                  <dd className="mt-0.5 truncate text-sm font-semibold tabular-nums">{h.value}</dd>
                </div>
              ))}
            </dl>
          </div>
        </div>

        <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
          <div
            className="grid w-full grid-cols-2 rounded-xl border border-border bg-muted/40 p-1 sm:w-auto"
            role="tablist"
            aria-label="Summary level"
          >
            {(
              [
                { id: "group", label: "By group", icon: Layers },
                { id: "company", label: "By company", icon: Building2 },
              ] as const
            ).map(({ id, label, icon: Icon }) => (
              <button
                key={id}
                type="button"
                role="tab"
                aria-selected={level === id}
                onClick={() => setLevel(id)}
                className={cn(
                  "inline-flex min-h-9 touch-manipulation items-center justify-center gap-1.5 rounded-lg px-4 text-xs font-semibold transition-colors",
                  level === id
                    ? "bg-primary text-primary-foreground shadow-sm"
                    : "text-muted-foreground hover:bg-secondary hover:text-foreground",
                )}
              >
                <Icon className="h-3.5 w-3.5" aria-hidden />
                {label}
              </button>
            ))}
          </div>
          <p className="text-[11px] text-muted-foreground">
            {isGroup
              ? `Groups from ERP company master (FactoryInfo group). Same-group flows are ${labels.noun} between different companies of one group; same-company inter-unit transfers stay excluded.`
              : mode === "purchase"
                ? "Individual buying companies and supplier ledgers."
                : "Individual selling companies and buyer ledgers."}
          </p>
        </div>

        {unmapped.length > 0 && (
          <div
            className="flex gap-2 rounded-xl border border-amber-500/40 bg-amber-500/10 px-3 py-2.5 text-xs text-amber-900 dark:text-amber-100"
            role="status"
          >
            <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
            <div className="min-w-0">
              <p className="font-semibold">
                {unmapped.length} {labels.counterpartyLedger}
                {unmapped.length === 1 ? "" : "s"} not linked to a group (shown as “
                {IC_UNMAPPED_GROUP}”)
              </p>
              <p className="mt-0.5 break-words opacity-90">
                {unmapped.map(([name, amt]) => `${name} (${formatSalesCurrency(amt)})`).join(" · ")}
              </p>
            </div>
          </div>
        )}

        {isGroup ? (
          <>
            <FlowTable
              key="group"
              level="group"
              flows={groupFlows}
              grand={grand}
              rows={rows}
              activeFrom={active.fromGroup}
              activeTo={active.toGroup}
              activePairFrom={active.fromCompany}
              activePairTo={active.toCompany}
              onSelectFlow={onSelectGroupFlow}
              onSelectPair={onSelectPair}
              onViewDetails={onViewDetails}
            />
            <GroupMatrix
              flows={groupFlows}
              sellers={report.groupSellers}
              buyers={report.groupBuyers}
              grand={grand}
              onSelectFlow={onSelectGroupFlow}
            />
            <div className="grid grid-cols-1 gap-3 sm:gap-4 xl:grid-cols-2">
              <RollupList
                title={labels.fromGroupRollup}
                icon={<Factory className="h-3.5 w-3.5" aria-hidden />}
                noun={["group", "groups"]}
                rows={report.groupSellers}
                total={grand.amt}
                active={active.fromGroup}
                onSelect={onSelectFromGroup}
              />
              <RollupList
                title={labels.toGroupRollup}
                icon={<Building2 className="h-3.5 w-3.5" aria-hidden />}
                noun={["group", "groups"]}
                rows={report.groupBuyers}
                total={grand.amt}
                active={active.toGroup}
                onSelect={onSelectToGroup}
              />
            </div>
          </>
        ) : (
          <>
            <FlowTable
              key="company"
              level="company"
              flows={companyFlows}
              grand={grand}
              rows={rows}
              activeFrom={active.fromCompany}
              activeTo={active.toCompany}
              activePairFrom={active.fromCompany}
              activePairTo={active.toCompany}
              onSelectFlow={onSelectPair}
              onSelectPair={onSelectPair}
              onViewDetails={onViewDetails}
            />
            <div className="grid grid-cols-1 gap-3 sm:gap-4 xl:grid-cols-2">
              <RollupList
                title={labels.fromCompanyRollup}
                icon={<Factory className="h-3.5 w-3.5" aria-hidden />}
                noun={["company", "companies"]}
                rows={report.companySellers}
                total={grand.amt}
                active={active.fromCompany}
                onSelect={onSelectFrom}
              />
              <RollupList
                title={labels.toCompanyRollup}
                icon={<Building2 className="h-3.5 w-3.5" aria-hidden />}
                noun={["company", "companies"]}
                rows={report.companyBuyers}
                total={grand.amt}
                active={active.toCompany}
                onSelect={onSelectTo}
              />
            </div>
          </>
        )}

        <ReportCard
          icon={<Grid3x3 className="h-3.5 w-3.5" aria-hidden />}
          title="Department × type matrix"
          subtitle={`RM / SF / FG split by Domestic and ${labels.foreignType}`}
        >
          <div className="overflow-x-auto">
            <table className="w-full min-w-[40rem] text-sm">
              <thead className="bg-muted/40">
                <tr>
                  <th rowSpan={2} className={cn(TH, "align-bottom")}>
                    Department
                  </th>
                  <th colSpan={2} className={cn(TH, "border-l border-border text-center")}>
                    Domestic
                  </th>
                  <th colSpan={2} className={cn(TH, "border-l border-border text-center")}>
                    {labels.foreignType}
                  </th>
                  <th colSpan={3} className={cn(TH, "border-l border-border text-center")}>
                    Total
                  </th>
                </tr>
                <tr>
                  <th className={cn(TH, "border-l border-border text-right")}>Qty</th>
                  <th className={cn(TH, "text-right")}>Amount</th>
                  <th className={cn(TH, "border-l border-border text-right")}>Qty</th>
                  <th className={cn(TH, "text-right")}>Amount</th>
                  <th className={cn(TH, "border-l border-border text-right")}>Qty</th>
                  <th className={cn(TH, "text-right")}>Amount</th>
                  <th className={cn(TH, "text-right")}>Share</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-border">
                {matrixRows.map((d) => {
                  const m = matrix[d];
                  const qty = m.dom.qty + m.exp.qty;
                  const amt = m.dom.amt + m.exp.amt;
                  return (
                    <tr key={d}>
                      <td className={TD}>
                        <span className="inline-flex items-center gap-2 font-medium">
                          <span
                            className={cn(
                              "h-2.5 w-2.5 rounded-full",
                              d === "Other" ? "bg-muted-foreground" : DEPT_BAR[d],
                            )}
                          />
                          {d === "RM"
                            ? "RM · Raw material"
                            : d === "SF"
                              ? "SF · Semi-finished"
                              : d === "FG"
                                ? "FG · Finished goods"
                                : "Other"}
                        </span>
                      </td>
                      <td
                        className={cn(TD, "border-l border-border text-right text-xs tabular-nums")}
                      >
                        {m.dom.qty ? formatSalesQuantity(m.dom.qty) : "—"}
                      </td>
                      <td className={cn(TD, "text-right text-xs tabular-nums")}>
                        {amountCell(m.dom.amt)}
                      </td>
                      <td
                        className={cn(TD, "border-l border-border text-right text-xs tabular-nums")}
                      >
                        {m.exp.qty ? formatSalesQuantity(m.exp.qty) : "—"}
                      </td>
                      <td className={cn(TD, "text-right text-xs tabular-nums")}>
                        {amountCell(m.exp.amt)}
                      </td>
                      <td
                        className={cn(TD, "border-l border-border text-right text-xs tabular-nums")}
                      >
                        {qty ? formatSalesQuantity(qty) : "—"}
                      </td>
                      <td className={cn(TD, "text-right font-semibold tabular-nums")}>
                        {amountCell(amt)}
                      </td>
                      <td
                        className={cn(
                          TD,
                          "text-right text-xs font-semibold tabular-nums text-primary",
                        )}
                      >
                        {formatPct(sharePct(amt, grand.amt))}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
              <tfoot>
                <tr className="border-t-2 border-primary/30 bg-primary/10 font-semibold">
                  <td className={TD}>Total</td>
                  <td className={cn(TD, "border-l border-border text-right text-xs tabular-nums")}>
                    {formatSalesQuantity(domTotal.qty)}
                  </td>
                  <td className={cn(TD, "text-right text-xs tabular-nums")}>
                    {formatSalesCurrency(domTotal.amt)}
                  </td>
                  <td className={cn(TD, "border-l border-border text-right text-xs tabular-nums")}>
                    {formatSalesQuantity(expTotal.qty)}
                  </td>
                  <td className={cn(TD, "text-right text-xs tabular-nums")}>
                    {formatSalesCurrency(expTotal.amt)}
                  </td>
                  <td className={cn(TD, "border-l border-border text-right text-xs tabular-nums")}>
                    {formatSalesQuantity(grand.qty)}
                  </td>
                  <td className={cn(TD, "text-right tabular-nums")}>
                    {formatSalesCurrency(grand.amt)}
                  </td>
                  <td className={cn(TD, "text-right text-xs tabular-nums text-primary")}>100%</td>
                </tr>
                <tr className="bg-muted/30 text-[11px] text-muted-foreground">
                  <td className={TD}>Type share</td>
                  <td
                    colSpan={2}
                    className={cn(TD, "border-l border-border text-right tabular-nums")}
                  >
                    {formatPct(sharePct(domTotal.amt, grand.amt))}
                  </td>
                  <td
                    colSpan={2}
                    className={cn(TD, "border-l border-border text-right tabular-nums")}
                  >
                    {formatPct(sharePct(expTotal.amt, grand.amt))}
                  </td>
                  <td colSpan={3} className={cn(TD, "border-l border-border")} />
                </tr>
              </tfoot>
            </table>
          </div>
        </ReportCard>
      </div>
    </LabelsContext.Provider>
  );
}
