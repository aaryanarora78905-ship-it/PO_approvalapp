import type { IntercompanySalesProductItem } from "@/lib/sales-dashboard-types";
import { formatSalesCurrency, formatSalesQuantity } from "@/lib/sales-dashboard-api";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { cn } from "@/lib/utils";

interface SalesIntercompanySalesProps {
  items: IntercompanySalesProductItem[];
  totalQuantity: number;
  totalAmount: number;
  source?: string;
  loading?: boolean;
  error?: string | null;
}

function TypeBadge({ type }: { type: string }) {
  const isExport = type.toLowerCase() === "export";
  return (
    <span
      className={cn(
        "inline-flex rounded-md px-2 py-0.5 text-[11px] font-medium",
        isExport ? "bg-sky-500/15 text-sky-800 dark:text-sky-200" : "bg-amber-500/15 text-amber-900 dark:text-amber-100",
      )}
    >
      {type || "Domestic"}
    </span>
  );
}

function rowKey(row: IntercompanySalesProductItem) {
  return `${row.rank}-${row.fromCompany}-${row.toCompany}-${row.saleType}-${row.productName}`;
}

export function SalesIntercompanySales({
  items,
  totalQuantity,
  totalAmount,
  source,
  loading = false,
  error = null,
}: SalesIntercompanySalesProps) {
  return (
    <section className="overflow-hidden rounded-2xl border border-border bg-card shadow-soft">
      <header className="border-b border-border px-3 py-2.5 sm:px-4 sm:py-3">
        <h2 className="text-sm font-semibold">Intercompany sales</h2>
        <p className="mt-0.5 text-[11px] leading-relaxed text-muted-foreground">
          Sales to group companies only. Same-company inter-unit transfers are excluded. Dashboard
          KPIs stay on figures excluding intercompany.
        </p>
        {!loading && !error && items.length > 0 && (
          <p className="mt-1 text-[11px] text-muted-foreground">
            Total: {formatSalesQuantity(totalQuantity)} qty · {formatSalesCurrency(totalAmount)}
            {source ? ` · ${source}` : ""}
          </p>
        )}
      </header>

      {error ? (
        <p className="px-4 py-6 text-sm text-destructive" role="alert">
          {error}
        </p>
      ) : (
        <>
          <div className="space-y-2 p-3 sm:hidden">
            {loading && items.length === 0 ? (
              <p className="py-6 text-center text-sm text-muted-foreground">Loading…</p>
            ) : items.length === 0 ? (
              <p className="py-6 text-center text-sm text-muted-foreground">
                No intercompany sales in this period for the selected companies.
              </p>
            ) : (
              items.map((row) => (
                <div
                  key={rowKey(row)}
                  className="rounded-xl border border-border bg-background/60 p-3 text-sm"
                >
                  <div className="flex items-start justify-between gap-2">
                    <p className="font-medium leading-snug">{row.productName}</p>
                    <TypeBadge type={row.saleType} />
                  </div>
                  <p className="mt-1.5 text-xs text-muted-foreground">
                    <span className="text-foreground/80">From:</span> {row.fromCompany || "—"}
                  </p>
                  <p className="mt-0.5 text-xs text-muted-foreground">
                    <span className="text-foreground/80">To:</span> {row.toCompany || "—"}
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
                </div>
              ))
            )}
          </div>

          <div className="hidden max-h-[min(70vh,32rem)] overflow-auto sm:block">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead className="w-[min(16%,10rem)]">From company</TableHead>
                  <TableHead className="w-[min(16%,10rem)]">To company</TableHead>
                  <TableHead className="w-24">Type</TableHead>
                  <TableHead>Product</TableHead>
                  <TableHead className="text-right">Quantity</TableHead>
                  <TableHead className="text-right">Amount</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {loading && items.length === 0 ? (
                  <TableRow>
                    <TableCell colSpan={6} className="py-8 text-center text-sm text-muted-foreground">
                      Loading intercompany sales…
                    </TableCell>
                  </TableRow>
                ) : items.length === 0 ? (
                  <TableRow>
                    <TableCell colSpan={6} className="py-8 text-center text-sm text-muted-foreground">
                      No intercompany sales in this period for the selected companies.
                    </TableCell>
                  </TableRow>
                ) : (
                  items.map((row) => (
                    <TableRow key={rowKey(row)}>
                      <TableCell className="max-w-[10rem] truncate text-xs" title={row.fromCompany}>
                        {row.fromCompany || "—"}
                      </TableCell>
                      <TableCell className="max-w-[10rem] truncate text-xs" title={row.toCompany}>
                        {row.toCompany || "—"}
                      </TableCell>
                      <TableCell>
                        <TypeBadge type={row.saleType} />
                      </TableCell>
                      <TableCell className="max-w-md truncate" title={row.productName}>
                        {row.productName}
                      </TableCell>
                      <TableCell className="text-right tabular-nums text-sm">
                        {formatSalesQuantity(row.quantity)}
                      </TableCell>
                      <TableCell className="text-right tabular-nums text-sm font-medium">
                        {formatSalesCurrency(row.amount)}
                      </TableCell>
                    </TableRow>
                  ))
                )}
              </TableBody>
            </Table>
          </div>
        </>
      )}
    </section>
  );
}
