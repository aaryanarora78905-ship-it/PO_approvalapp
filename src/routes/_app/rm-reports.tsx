import { useMemo, type ReactNode } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { Download, Loader2, RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  downloadRmReportCsv,
  formatRmCell,
  getRmStockReport,
  getWeeklyRmConsumedReport,
  type RmAutoMailReportResult,
  type RmReportCell,
  type RmReportTable,
} from "@/lib/rm-reports-api";
import { cn } from "@/lib/utils";

type RmReportTab = "stock" | "weekly";

type RmReportsSearch = {
  tab?: RmReportTab;
};

export const Route = createFileRoute("/_app/rm-reports")({
  head: () => ({ meta: [{ title: "RM Reports — PO Portal" }] }),
  validateSearch: (search: Record<string, unknown>): RmReportsSearch => ({
    tab: search.tab === "weekly" ? "weekly" : "stock",
  }),
  component: RmReportsPage,
});

const TABS: { key: RmReportTab; label: string }[] = [
  { key: "stock", label: "RM Stock" },
  { key: "weekly", label: "Weekly RM Consumed" },
];

function RmReportsPage() {
  const search = Route.useSearch();
  const navigate = Route.useNavigate();
  const tab: RmReportTab = search.tab === "weekly" ? "weekly" : "stock";

  const stockQuery = useQuery({
    queryKey: ["rm-reports", "stock"],
    queryFn: getRmStockReport,
    enabled: tab === "stock",
    staleTime: 5 * 60_000,
    refetchOnWindowFocus: false,
  });

  const weeklyQuery = useQuery({
    queryKey: ["rm-reports", "weekly"],
    queryFn: getWeeklyRmConsumedReport,
    enabled: tab === "weekly",
    staleTime: 5 * 60_000,
    refetchOnWindowFocus: false,
  });

  const active = tab === "weekly" ? weeklyQuery : stockQuery;
  const result = active.data;

  function setTab(next: RmReportTab) {
    void navigate({ to: "/rm-reports", search: { tab: next }, replace: true });
  }

  function onDownload() {
    if (!result) return;
    const stamp = new Date().toISOString().slice(0, 10);
    if (tab === "stock") {
      const table = result.tables[0];
      if (!table) return;
      downloadRmReportCsv(`rm-stock-report-${stamp}.csv`, [
        {
          title: result.title,
          columns: table.columns,
          rows: table.rows.map((row) => row.map((cell) => formatRmCell(cell))),
        },
      ]);
      return;
    }
    downloadRmReportCsv(`weekly-rm-consumed-${stamp}.csv`, weeklyCsvTables(result));
  }

  return (
    <div className="space-y-5 pb-24 md:pb-0">
      <div className="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
        <div>
          <p className="text-[11px] font-semibold uppercase tracking-[0.18em] text-primary">ERP reports</p>
          <h1 className="mt-1 text-2xl font-semibold tracking-tight md:text-3xl">RM Reports</h1>
        </div>
        <div className="flex flex-wrap gap-2">
          <Button type="button" variant="outline" onClick={() => void active.refetch()} disabled={active.isFetching}>
            {active.isFetching ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <RefreshCw className="mr-2 h-4 w-4" />}
            Refresh
          </Button>
          <Button type="button" onClick={onDownload} disabled={!result || active.isFetching}>
            <Download className="mr-2 h-4 w-4" />
            Download CSV
          </Button>
        </div>
      </div>

      <div className="inline-flex rounded-xl border border-border bg-card p-1 shadow-sm">
        {TABS.map((item) => (
          <button
            key={item.key}
            type="button"
            onClick={() => setTab(item.key)}
            className={cn(
              "rounded-lg px-4 py-2 text-sm font-medium transition-colors",
              tab === item.key
                ? "bg-primary text-primary-foreground shadow-sm"
                : "text-muted-foreground hover:bg-secondary/80 hover:text-foreground",
            )}
          >
            {item.label}
          </button>
        ))}
      </div>

      {active.isError && (
        <p className="text-sm text-destructive">{(active.error as Error).message}</p>
      )}

      {active.isFetching && !result && (
        <div className="flex items-center gap-2 py-10 text-sm text-muted-foreground">
          <Loader2 className="h-4 w-4 animate-spin" />
          Loading {tab === "weekly" ? "Weekly RM Consumed" : "RM Stock"}…
        </div>
      )}

      {result && (
        <div className="space-y-4">
          {tab === "stock" ? (
            <StockTable table={result.tables[0]} generatedAt={result.generatedAt} updating={active.isFetching} />
          ) : (
            <WeeklyConsumedView result={result} updating={active.isFetching} />
          )}
        </div>
      )}
    </div>
  );
}

function StockTable({
  table,
  generatedAt,
  updating,
}: {
  table?: RmReportTable;
  generatedAt?: string;
  updating?: boolean;
}) {
  if (!table) {
    return <p className="text-sm text-muted-foreground">No stock rows returned.</p>;
  }
  return (
    <ReportCard
      title="RM Stock Report"
      subtitle="Unit wise · KGS"
      generatedAt={generatedAt}
      updating={updating}
    >
      <PlainTable
        columns={table.columns.map((col, i) => (i === 0 ? "Subgroup" : col))}
        rows={table.rows}
        firstColLeft
        emphasizeRow={(row, idx) => idx === table.rows.length - 1 || isTotalLabel(row[0])}
      />
    </ReportCard>
  );
}

function WeeklyConsumedView({
  result,
  updating,
}: {
  result: RmAutoMailReportResult;
  updating?: boolean;
}) {
  const detail = result.tables[0];
  const summary = result.tables[1];
  const grouped = useMemo(() => groupWeeklyRows(detail), [detail]);

  if (!detail) {
    return <p className="text-sm text-muted-foreground">No weekly consumption rows returned.</p>;
  }

  const weekColumns = detail.columns.slice(1);

  return (
    <div className="space-y-4">
      <ReportCard
        title="Weekly RM Consumed"
        subtitle="Average per day · unit wise"
        generatedAt={result.generatedAt}
        updating={updating}
      >
        <div className="overflow-x-auto">
          <table className="min-w-full border-separate border-spacing-0 text-sm">
            <thead>
              <tr>
                {weekColumns.map((col, i) => (
                  <th
                    key={col}
                    className={cn(
                      "sticky top-0 z-20 border-b border-primary/30 bg-primary px-3 py-3 text-[11px] font-semibold uppercase tracking-wide text-primary-foreground",
                      i === 0 ? "sticky left-0 z-30 min-w-[10rem] text-left" : "min-w-[8.5rem] text-right",
                    )}
                  >
                    <HeaderLabel value={col} align={i === 0 ? "left" : "right"} />
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {grouped.map((block, blockIdx) =>
                block.kind === "company" ? (
                  <CompanyBlock
                    key={`c-${blockIdx}-${block.company}`}
                    company={block.company}
                    rows={block.rows}
                    colCount={weekColumns.length}
                  />
                ) : (
                  <tr key={`g-${blockIdx}`} className="bg-primary/10">
                    <td className="sticky left-0 z-10 border-t border-primary/20 bg-primary/10 px-3 py-2.5 text-left text-sm font-semibold">
                      Grand Total
                    </td>
                    {block.row.slice(2).map((cell, i) => (
                      <td
                        key={i}
                        className="border-t border-primary/20 px-3 py-2.5 text-right text-sm font-semibold tabular-nums"
                      >
                        {formatRmCell(cell)}
                      </td>
                    ))}
                  </tr>
                ),
              )}
            </tbody>
          </table>
        </div>
      </ReportCard>

      {summary && (
        <ReportCard title="Summary Report" subtitle="Quality totals across units">
          <PlainTable
            columns={summary.columns}
            rows={summary.rows}
            firstColLeft
            emphasizeRow={(row) => isTotalLabel(row[0])}
          />
        </ReportCard>
      )}
    </div>
  );
}

function CompanyBlock({
  company,
  rows,
  colCount,
}: {
  company: string;
  rows: RmReportCell[][];
  colCount: number;
}) {
  return (
    <>
      <tr>
        <td
          colSpan={colCount}
          className="sticky left-0 border-y border-border bg-secondary/80 px-3 py-2 text-left text-xs font-semibold uppercase tracking-[0.14em] text-foreground"
        >
          {company}
        </td>
      </tr>
      {rows.map((row, idx) => {
        const total = isTotalLabel(row[1]);
        return (
          <tr
            key={`${company}-${idx}`}
            className={cn(
              "transition-colors hover:bg-primary/5",
              total ? "bg-muted/70" : idx % 2 === 1 ? "bg-muted/30" : "bg-card",
            )}
          >
            {row.slice(1).map((cell, i) => (
              <td
                key={i}
                className={cn(
                  "border-b border-border/70 px-3 py-2 tabular-nums",
                  i === 0
                    ? "sticky left-0 z-10 min-w-[10rem] bg-inherit text-left font-medium"
                    : "text-right",
                  total && "font-semibold",
                  isZero(cell) && !total && "text-muted-foreground",
                )}
              >
                {formatRmCell(cell)}
              </td>
            ))}
          </tr>
        );
      })}
    </>
  );
}

function PlainTable({
  columns,
  rows,
  firstColLeft,
  emphasizeRow,
}: {
  columns: string[];
  rows: RmReportCell[][];
  firstColLeft?: boolean;
  emphasizeRow?: (row: RmReportCell[], idx: number) => boolean;
}) {
  return (
    <div className="overflow-x-auto">
      <table className="min-w-full border-separate border-spacing-0 text-sm">
        <thead>
          <tr>
            {columns.map((col, i) => (
              <th
                key={`${col}-${i}`}
                className={cn(
                  "sticky top-0 z-20 border-b border-primary/30 bg-primary px-3 py-3 text-[11px] font-semibold uppercase tracking-wide text-primary-foreground",
                  firstColLeft && i === 0
                    ? "sticky left-0 z-30 min-w-[11rem] text-left"
                    : "min-w-[7.5rem] text-right",
                )}
              >
                <HeaderLabel value={col} align={firstColLeft && i === 0 ? "left" : "right"} />
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row, idx) => {
            const strong = emphasizeRow?.(row, idx) ?? false;
            return (
              <tr
                key={idx}
                className={cn(
                  "transition-colors hover:bg-primary/5",
                  strong ? "bg-primary/10" : idx % 2 === 1 ? "bg-muted/30" : "bg-card",
                )}
              >
                {columns.map((_, colIdx) => (
                  <td
                    key={colIdx}
                    className={cn(
                      "border-b border-border/70 px-3 py-2 tabular-nums",
                      firstColLeft && colIdx === 0
                        ? "sticky left-0 z-10 bg-inherit text-left font-medium"
                        : "text-right",
                      strong && "border-t border-primary/20 font-semibold",
                      isZero(row[colIdx] ?? null) && !strong && "text-muted-foreground",
                    )}
                  >
                    {firstColLeft && colIdx === 0 && strong && !String(row[0] ?? "").trim()
                      ? "Total"
                      : formatRmCell(row[colIdx] ?? null)}
                  </td>
                ))}
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

function HeaderLabel({ value, align }: { value: string; align: "left" | "right" }) {
  const week = value.match(/^(WEEK-\d+)\s*:\s*\((.+)\)$/i);
  if (!week) return <span className="normal-case tracking-normal">{value}</span>;
  return (
    <span
      className={cn(
        "flex flex-col gap-0.5 normal-case tracking-normal",
        align === "left" ? "items-start" : "items-end",
      )}
    >
      <span className="text-[11px] font-semibold uppercase tracking-wide">{week[1]}</span>
      <span className="max-w-[7.5rem] text-[10px] font-normal leading-tight text-primary-foreground/80">{week[2]}</span>
    </span>
  );
}

function ReportCard({
  title,
  subtitle,
  generatedAt,
  updating,
  children,
}: {
  title: string;
  subtitle?: string;
  generatedAt?: string;
  updating?: boolean;
  children: ReactNode;
}) {
  return (
    <div className="overflow-hidden rounded-2xl border border-border bg-card shadow-sm">
      <div className="flex flex-col gap-1 border-b border-border px-4 py-3 sm:flex-row sm:items-end sm:justify-between">
        <div>
          <h2 className="text-base font-semibold tracking-tight">{title}</h2>
          {subtitle ? <p className="text-xs text-muted-foreground">{subtitle}</p> : null}
        </div>
        {generatedAt ? (
          <p className="text-[11px] text-muted-foreground">
            {new Date(generatedAt).toLocaleString("en-IN")}
            {updating ? " · updating…" : ""}
          </p>
        ) : null}
      </div>
      {children}
    </div>
  );
}

type WeeklyBlock =
  | { kind: "company"; company: string; rows: RmReportCell[][] }
  | { kind: "grand"; row: RmReportCell[] };

function groupWeeklyRows(table?: RmReportTable): WeeklyBlock[] {
  if (!table) return [];
  const blocks: WeeklyBlock[] = [];
  let current: { kind: "company"; company: string; rows: RmReportCell[][] } | null = null;
  for (const row of table.rows) {
    const company = String(row[0] ?? "").trim();
    if (company.toLowerCase() === "grand total") {
      current = null;
      blocks.push({ kind: "grand", row });
      continue;
    }
    if (!current || current.company !== company) {
      current = { kind: "company", company, rows: [] };
      blocks.push(current);
    }
    current.rows.push(row);
  }
  return blocks;
}

function weeklyCsvTables(result: RmAutoMailReportResult) {
  const out: { title: string; columns: string[]; rows: string[][] }[] = [];
  const detail = result.tables[0];
  if (detail) {
    out.push({
      title: result.title,
      columns: detail.columns,
      rows: detail.rows.map((row) => row.map((cell) => formatRmCell(cell))),
    });
  }
  const summary = result.tables[1];
  if (summary) {
    out.push({
      title: "Summary Report",
      columns: summary.columns,
      rows: summary.rows.map((row) => row.map((cell) => formatRmCell(cell))),
    });
  }
  return out;
}

function isTotalLabel(value: RmReportCell): boolean {
  const text = String(value ?? "").trim().toLowerCase();
  return text === "total" || text === "grand total";
}

function isZero(value: RmReportCell): boolean {
  if (value == null || value === "") return false;
  if (typeof value === "number") return value === 0;
  const numeric = Number(String(value).replace(/,/g, ""));
  return Number.isFinite(numeric) && numeric === 0;
}
