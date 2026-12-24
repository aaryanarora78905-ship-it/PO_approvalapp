import type { ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { Download, Loader2 } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  formatInvoiceAmount,
  formatInvoiceDate,
  formatQty,
  getSalesInvoiceDetail,
  isInr,
  type SalesInvoiceDetail,
  type SalesInvoiceField,
  type SalesInvoiceKey,
  type SalesInvoiceParty,
} from "@/lib/sales-invoice-viewer-api";
import { cn } from "@/lib/utils";

export function InvoiceTypeBadge({ type, className }: { type: "domestic" | "export"; className?: string }) {
  return (
    <Badge
      variant="outline"
      className={cn(
        "shrink-0 px-1.5 py-0 text-[10px] font-semibold uppercase tracking-wide",
        type === "export"
          ? "border-sky-500/40 bg-sky-500/10 text-sky-700 dark:text-sky-300"
          : "border-emerald-500/40 bg-emerald-500/10 text-emerald-700 dark:text-emerald-300",
        className,
      )}
    >
      {type === "export" ? "Export" : "Domestic"}
    </Badge>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="rounded-xl border border-border bg-card p-3">
      <h3 className="mb-2 text-xs font-semibold uppercase tracking-wide text-muted-foreground">{title}</h3>
      {children}
    </section>
  );
}

function Party({ title, party, fallback }: { title: string; party: SalesInvoiceParty; fallback?: string }) {
  const empty = !party.name && !party.address;
  return (
    <Section title={title}>
      {empty ? (
        <p className="text-sm text-muted-foreground">{fallback ?? "—"}</p>
      ) : (
        <div className="space-y-1 text-sm">
          {party.name ? <p className="break-words font-semibold leading-snug">{party.name}</p> : null}
          {party.address ? (
            <p className="whitespace-pre-line text-xs leading-relaxed text-muted-foreground">{party.address}</p>
          ) : null}
          {party.gstNo ? <p className="text-xs">GSTIN: <span className="font-medium">{party.gstNo}</span></p> : null}
          {party.panNo ? <p className="text-xs">PAN: <span className="font-medium">{party.panNo}</span></p> : null}
        </div>
      )}
    </Section>
  );
}

function FieldGrid({ fields }: { fields: SalesInvoiceField[] }) {
  return (
    <dl className="grid grid-cols-2 gap-x-3 gap-y-2 text-xs sm:grid-cols-3 lg:grid-cols-4">
      {fields.map((f) => (
        <div key={f.label} className="min-w-0">
          <dt className="text-muted-foreground">{f.label}</dt>
          <dd className="mt-0.5 break-words font-medium">{f.value}</dd>
        </div>
      ))}
    </dl>
  );
}

function TotalRow({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  return (
    <div className={cn("flex items-baseline justify-between gap-3", strong && "border-t border-border pt-1.5 text-base font-semibold")}>
      <span className={cn(!strong && "text-muted-foreground")}>{label}</span>
      <span className="tabular-nums">{value}</span>
    </div>
  );
}

function DetailBody({ d }: { d: SalesInvoiceDetail }) {
  const cur = d.currency || "INR";
  const money = (n: number) => formatInvoiceAmount(n, cur);
  const t = d.totals;
  const taxPrefix = t.taxIncluded ? "Add: " : "";
  const showGstSplit = d.lines.some((l) => l.cgstAmt || l.sgstAmt);

  return (
    <div className="space-y-3">
      <Section title="Seller">
        <p className="break-words font-semibold">{d.companyName}</p>
        {d.companyAddress ? (
          <p className="mt-1 whitespace-pre-line text-xs leading-relaxed text-muted-foreground">{d.companyAddress}</p>
        ) : null}
        <div className="mt-1 flex flex-wrap gap-x-4 text-xs">
          {d.companyGstNo ? <span>GSTIN: <b className="font-medium">{d.companyGstNo}</b></span> : null}
          {d.companyIec ? <span>IEC: <b className="font-medium">{d.companyIec}</b></span> : null}
        </div>
      </Section>

      <div className="grid gap-3 md:grid-cols-2">
        <Party title="Buyer (billed to)" party={d.buyer} />
        <Party title="Consignee (shipped to)" party={d.consignee} fallback="Same as buyer" />
      </div>

      {d.notifier ? (
        <Section title="Notify party">
          <p className="whitespace-pre-line text-sm">{d.notifier}</p>
        </Section>
      ) : null}

      {d.references.length > 0 ? (
        <Section title="Invoice references">
          <FieldGrid fields={d.references} />
        </Section>
      ) : null}

      {d.shipping.length > 0 ? (
        <Section title={d.type === "export" ? "Shipping & export details" : "Despatch details"}>
          <FieldGrid fields={d.shipping} />
        </Section>
      ) : null}

      <Section title={`Line items (${d.lines.length})`}>
        <div className="space-y-2 md:hidden">
          {d.lines.map((l) => (
            <article key={l.srNo} className="rounded-lg border border-border p-2.5 text-xs">
              <div className="flex items-start justify-between gap-2">
                <div className="min-w-0">
                  <p className="break-words font-semibold leading-snug">{l.commodity || l.description || "—"}</p>
                  {l.commodity && l.description ? (
                    <p className="mt-0.5 break-words text-muted-foreground">{l.description}</p>
                  ) : null}
                </div>
                <span className="shrink-0 font-semibold tabular-nums">{money(l.amount)}</span>
              </div>
              <dl className="mt-2 grid grid-cols-3 gap-1.5">
                <div><dt className="text-muted-foreground">Qty</dt><dd className="tabular-nums">{formatQty(l.qty)} {l.uom}</dd></div>
                <div><dt className="text-muted-foreground">Rate</dt><dd className="tabular-nums">{formatQty(l.rate)}</dd></div>
                <div><dt className="text-muted-foreground">HSN</dt><dd>{l.hsn || "—"}</dd></div>
                <div><dt className="text-muted-foreground">Net wt</dt><dd className="tabular-nums">{formatQty(l.netWt)}</dd></div>
                <div><dt className="text-muted-foreground">Gross wt</dt><dd className="tabular-nums">{formatQty(l.grossWt)}</dd></div>
                <div><dt className="text-muted-foreground">Pkgs</dt><dd>{l.packages || "—"}</dd></div>
                {l.cgstAmt || l.sgstAmt ? (
                  <div className="col-span-3 text-muted-foreground">
                    CGST {l.cgstRate}%: {money(l.cgstAmt)} · SGST {l.sgstRate}%: {money(l.sgstAmt)}
                  </div>
                ) : null}
                {l.igstAmt ? (
                  <div className="col-span-3 text-muted-foreground">IGST {l.igstRate}%: {money(l.igstAmt)}</div>
                ) : null}
              </dl>
            </article>
          ))}
        </div>
        <div className="hidden overflow-x-auto md:block">
          <table className="w-full text-xs">
            <thead>
              <tr className="border-b border-border text-left text-muted-foreground">
                <th className="py-1.5 pr-2">#</th>
                <th className="py-1.5 pr-2">Description</th>
                <th className="py-1.5 pr-2">HSN</th>
                <th className="py-1.5 pr-2">Pkgs</th>
                <th className="py-1.5 pr-2 text-right">Qty</th>
                <th className="py-1.5 pr-2 text-right">Rate</th>
                <th className="py-1.5 pr-2 text-right">Amount</th>
                <th className="py-1.5 pr-2 text-right">Net / Gross wt</th>
                {showGstSplit ? <th className="py-1.5 pr-2 text-right">CGST + SGST</th> : null}
                <th className="py-1.5 text-right">IGST</th>
              </tr>
            </thead>
            <tbody>
              {d.lines.map((l) => (
                <tr key={l.srNo} className="border-b border-border/60 align-top">
                  <td className="py-1.5 pr-2">{l.srNo}</td>
                  <td className="py-1.5 pr-2">
                    <div className="font-medium">{l.commodity || "—"}</div>
                    {l.description ? <div className="text-muted-foreground">{l.description}</div> : null}
                  </td>
                  <td className="py-1.5 pr-2">{l.hsn}</td>
                  <td className="py-1.5 pr-2">{l.packages}</td>
                  <td className="whitespace-nowrap py-1.5 pr-2 text-right tabular-nums">{formatQty(l.qty)} {l.uom}</td>
                  <td className="py-1.5 pr-2 text-right tabular-nums">{formatQty(l.rate)}</td>
                  <td className="whitespace-nowrap py-1.5 pr-2 text-right font-medium tabular-nums">{money(l.amount)}</td>
                  <td className="whitespace-nowrap py-1.5 pr-2 text-right tabular-nums">
                    {formatQty(l.netWt)} / {formatQty(l.grossWt)}
                  </td>
                  {showGstSplit ? (
                    <td className="whitespace-nowrap py-1.5 pr-2 text-right tabular-nums">
                      {l.cgstAmt || l.sgstAmt ? `${money(l.cgstAmt + l.sgstAmt)} (${l.cgstRate + l.sgstRate}%)` : "—"}
                    </td>
                  ) : null}
                  <td className="whitespace-nowrap py-1.5 text-right tabular-nums">
                    {l.igstAmt ? `${money(l.igstAmt)} (${l.igstRate}%)` : "—"}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Section>

      <div className="grid gap-3 md:grid-cols-2">
        <Section title="Quantities">
          <div className="space-y-1 text-sm">
            <TotalRow label="Total qty" value={formatQty(t.totalQty)} />
            <TotalRow label="Net weight" value={formatQty(t.netWt)} />
            <TotalRow label="Gross weight" value={formatQty(t.grossWt)} />
          </div>
        </Section>
        <Section title={`Totals (${cur.toUpperCase()})`}>
          <div className="space-y-1 text-sm">
            <TotalRow label="Taxable value" value={money(t.taxable)} />
            {t.cgst ? <TotalRow label={`${taxPrefix}CGST`} value={money(t.cgst)} /> : null}
            {t.sgst ? <TotalRow label={`${taxPrefix}SGST`} value={money(t.sgst)} /> : null}
            {t.igst ? (
              <TotalRow label={`${taxPrefix}IGST${t.taxIncluded ? "" : " (not charged)"}`} value={money(t.igst)} />
            ) : null}
            {t.freight ? <TotalRow label="Freight" value={money(t.freight)} /> : null}
            {t.tcs ? <TotalRow label={`TCS (${t.tcsPercent}%)`} value={money(t.tcs)} /> : null}
            <TotalRow label="Invoice total" value={money(t.grandTotal)} strong />
            {!isInr(cur) && d.exchangeRate > 1 ? (
              <p className="text-xs text-muted-foreground">
                ≈ {formatInvoiceAmount(t.grandTotal * d.exchangeRate, "INR")} @ {d.exchangeRate}
              </p>
            ) : null}
            {t.amountInWords ? <p className="pt-1 text-xs text-muted-foreground">{t.amountInWords}</p> : null}
          </div>
        </Section>
      </div>

      {d.remarks ? (
        <Section title="Remarks">
          <p className="whitespace-pre-line text-xs leading-relaxed">{d.remarks}</p>
        </Section>
      ) : null}
      {d.bankDetails ? (
        <Section title="Bank details">
          <p className="whitespace-pre-line text-xs leading-relaxed">{d.bankDetails}</p>
        </Section>
      ) : null}
    </div>
  );
}

export function SalesInvoiceDetailDialog({
  invoice,
  onOpenChange,
  onDownload,
  downloading,
}: {
  invoice: SalesInvoiceKey | null;
  onOpenChange: (open: boolean) => void;
  onDownload: (key: SalesInvoiceKey) => void;
  downloading: boolean;
}) {
  const query = useQuery({
    queryKey: ["sales-invoice-detail", invoice?.type, invoice?.invNo, invoice?.companyId, invoice?.suffix, invoice?.merchant],
    queryFn: ({ signal }) => getSalesInvoiceDetail(invoice!, signal),
    enabled: invoice != null,
    staleTime: 5 * 60_000,
    retry: 1,
  });
  const d = query.data;

  return (
    <Dialog open={invoice != null} onOpenChange={onOpenChange}>
      <DialogContent
        className={cn(
          "flex h-[100dvh] max-h-[100dvh] w-full max-w-none flex-col gap-0 overflow-hidden rounded-none p-0",
          "sm:h-[92dvh] sm:max-h-[92dvh] sm:w-[calc(100%-2rem)] sm:max-w-5xl sm:rounded-xl sm:p-0",
        )}
      >
        <DialogHeader className="shrink-0 space-y-1 border-b border-border px-4 pb-3 pr-12 pt-[max(1rem,env(safe-area-inset-top))] text-left sm:pt-4">
          <div className="flex flex-wrap items-center gap-2">
            {invoice ? <InvoiceTypeBadge type={invoice.type} /> : null}
            {d?.cancelled ? (
              <Badge variant="destructive" className="px-1.5 py-0 text-[10px] uppercase">Cancelled</Badge>
            ) : null}
            {d?.merchant ? (
              <Badge variant="secondary" className="px-1.5 py-0 text-[10px] uppercase">Merchant export</Badge>
            ) : null}
          </div>
          <DialogTitle className="break-all text-lg">{d?.displayNo || invoice?.displayNo || invoice?.invNo}</DialogTitle>
          <DialogDescription className="break-words text-xs">
            {d
              ? `${d.typeOfInvoice} · ${formatInvoiceDate(d.invDate)} · ${d.companyName}${d.suffix ? ` · FY ${d.suffix}` : ""}`
              : "Loading invoice…"}
          </DialogDescription>
        </DialogHeader>

        <div className="min-h-0 flex-1 overflow-y-auto bg-muted/30 px-3 py-3 sm:px-4">
          {query.isLoading ? (
            <div className="space-y-3">
              {Array.from({ length: 5 }).map((_, i) => (
                <div key={i} className="h-24 animate-pulse rounded-xl border border-border bg-muted/60" />
              ))}
            </div>
          ) : query.isError ? (
            <div className="rounded-xl border border-destructive/40 bg-destructive/5 p-4 text-sm text-destructive" role="alert">
              {query.error instanceof Error ? query.error.message : "Failed to load invoice."}
              <Button variant="outline" className="mt-3 h-11 min-w-[6rem]" onClick={() => void query.refetch()}>
                Retry
              </Button>
            </div>
          ) : d ? (
            <DetailBody d={d} />
          ) : null}
        </div>

        <div className="flex shrink-0 items-center justify-between gap-3 border-t border-border bg-background px-4 py-3 pb-[max(0.75rem,env(safe-area-inset-bottom))]">
          <div className="min-w-0">
            <p className="text-[11px] text-muted-foreground">Invoice total</p>
            <p className="truncate text-base font-semibold tabular-nums">
              {d ? formatInvoiceAmount(d.totals.grandTotal, d.currency) : "—"}
            </p>
          </div>
          <div className="flex shrink-0 gap-2">
            <DialogClose asChild>
              <Button type="button" variant="outline" className="h-11 px-4 sm:hidden">
                Close
              </Button>
            </DialogClose>
            <Button
              type="button"
              className="h-11 gap-2 px-4 sm:px-5"
              disabled={!invoice || downloading}
              onClick={() => invoice && onDownload(invoice)}
            >
              {downloading ? <Loader2 className="h-4 w-4 animate-spin" /> : <Download className="h-4 w-4" />}
              <span className="sm:hidden">PDF</span>
              <span className="hidden sm:inline">Download PDF</span>
            </Button>
          </div>
        </div>
      </DialogContent>
    </Dialog>
  );
}
