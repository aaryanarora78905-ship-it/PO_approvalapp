import { Fragment, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  AlertCircle,
  AlertTriangle,
  CheckCircle2,
  Download,
  FileText,
  Inbox,
  Info,
  Landmark,
  Loader2,
  Lock,
  Pencil,
  RefreshCw,
  RotateCcw,
  Scale,
  Trash2,
  XCircle,
} from "lucide-react";
import { toast } from "sonner";
import {
  cancelIcegateFetch,
  deleteIcegateUpload,
  downloadGstr1Excel,
  einvoiceKey,
  fetchIcegateFromErp,
  getEInvoiceCompare,
  getGstr1Report,
  getIcegateFetchStatus,
  getIcegateStatus,
  saveHsnDescription,
  saveHsnLineOverride,
  type EInvoiceCompare,
  type EInvoiceRow,
  type GstDocumentSeries,
  type Gstr1HsnLine,
  type HsnOverrideField,
  type Gstr1IcegateExtra,
  type Gstr1IcegateSummary,
  type Gstr1B2bRow,
  type Gstr1B2clRow,
  type Gstr1B2csRow,
  type Gstr1Exception,
  type Gstr1ExpRow,
  type Gstr1HsnRow,
  type Gstr1LedgerReconRow,
  type Gstr1NilRow,
  type Gstr1NoteRow,
  type Gstr1Report,
  type Gstr1SalesRegisterRow,
  type Gstr1TrialBalanceRow,
} from "@/lib/gst-api";
import { EInvoiceCell, EInvoiceFetchButton, EInvoiceSummary, einvoiceTone } from "@/components/gst/EInvoiceCheck";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";

const SELECT_CLASS =
  "h-9 w-full rounded-md border border-border bg-background px-3 text-sm outline-none focus:border-ring focus:ring-2 focus:ring-ring/20 disabled:opacity-50";

const PAGE_SIZE = 200;

const money = new Intl.NumberFormat("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const count = new Intl.NumberFormat("en-IN");
const qty = new Intl.NumberFormat("en-IN", { maximumFractionDigits: 3 });

function fmtMoney(v: number | null | undefined): string {
  return money.format(v ?? 0);
}

function fmtDate(v: string | null | undefined): string {
  if (!v) return "";
  const d = new Date(v.slice(0, 10) + "T00:00:00");
  if (Number.isNaN(d.getTime())) return v;
  return d.toLocaleDateString("en-GB", { day: "2-digit", month: "short", year: "numeric" });
}

function monthRange(month: string): { from: string; to: string } {
  const [y, m] = month.split("-").map(Number);
  const last = new Date(y, m, 0).getDate();
  const mm = String(m).padStart(2, "0");
  return { from: `${y}-${mm}-01`, to: `${y}-${mm}-${String(last).padStart(2, "0")}` };
}

function formatMonth(month: string): string {
  const [y, m] = month.split("-").map(Number);
  if (!y || !m) return month;
  return new Date(y, m - 1, 1).toLocaleDateString("en-GB", { month: "long", year: "numeric" });
}

// ---------------------------------------------------------------- generic table

interface Column<T> {
  header: string;
  /** Numeric columns are right-aligned and summed in the totals row when `sum` is set. */
  value?: (r: T) => number;
  cell?: (r: T) => ReactNode;
  sum?: boolean;
  format?: "money" | "count" | "qty" | "rate";
  mono?: boolean;
  /** Mobile card placement. */
  role?: "title" | "subtitle" | "hide";
  className?: string;
}

function formatNumber(v: number, format: Column<unknown>["format"]): string {
  if (format === "count") return count.format(v);
  if (format === "qty") return qty.format(v);
  if (format === "rate") return `${qty.format(v)}%`;
  return fmtMoney(v);
}

function renderCell<T>(col: Column<T>, row: T): ReactNode {
  if (col.cell) return col.cell(row);
  if (col.value) return formatNumber(col.value(row), col.format);
  return null;
}

function DataTable<T>({
  rows,
  columns,
  rowKey,
  rowClassName,
  empty = "Nothing to report in this section.",
}: {
  rows: T[];
  columns: Column<T>[];
  rowKey: (r: T, i: number) => string;
  rowClassName?: (r: T) => string | false | undefined;
  empty?: string;
}) {
  const [limit, setLimit] = useState(PAGE_SIZE);
  const visible = rows.slice(0, limit);
  const hasTotals = columns.some((c) => c.sum);
  const totals = useMemo(
    () => columns.map((c) => (c.sum && c.value ? rows.reduce((s, r) => s + (c.value?.(r) ?? 0), 0) : null)),
    [columns, rows],
  );

  if (rows.length === 0) {
    return (
      <div className="flex flex-col items-center px-5 py-10 text-center">
        <Inbox className="mb-2 h-6 w-6 text-primary" />
        <p className="text-sm text-muted-foreground">{empty}</p>
      </div>
    );
  }

  const title = columns.find((c) => c.role === "title");
  const subtitle = columns.find((c) => c.role === "subtitle");
  const cardFields = columns.filter((c) => c !== title && c !== subtitle && c.role !== "hide");
  const firstTextIndex = columns.findIndex((c) => !c.value);

  return (
    <>
      <div className="hidden overflow-x-auto md:block">
        <table className="w-full border-collapse text-sm">
          <thead>
            <tr className="bg-primary/10 text-left text-xs text-primary">
              {columns.map((c) => (
                <th
                  key={c.header}
                  className={cn("whitespace-nowrap px-3 py-2 font-semibold", c.value && "text-right", c.className)}
                >
                  {c.header}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {visible.map((r, i) => (
              <tr
                key={rowKey(r, i)}
                className={cn(
                  "border-b border-border/70",
                  i % 2 === 0 ? "bg-card" : "bg-muted/30",
                  rowClassName?.(r),
                )}
              >
                {columns.map((c) => (
                  <td
                    key={c.header}
                    className={cn(
                      "px-3 py-1.5 align-top",
                      c.value && "whitespace-nowrap text-right tabular-nums",
                      c.mono && "font-mono text-xs",
                      c.className,
                    )}
                  >
                    {renderCell(c, r)}
                  </td>
                ))}
              </tr>
            ))}
            {hasTotals ? (
              <tr className="bg-primary/5 font-semibold">
                {columns.map((c, i) => (
                  <td
                    key={c.header}
                    className={cn("px-3 py-2", c.value && "whitespace-nowrap text-right tabular-nums")}
                  >
                    {totals[i] !== null
                      ? formatNumber(totals[i] ?? 0, c.format)
                      : i === Math.max(firstTextIndex, 0)
                        ? `Total (${count.format(rows.length)})`
                        : null}
                  </td>
                ))}
              </tr>
            ) : null}
          </tbody>
        </table>
      </div>

      <div className="divide-y divide-border md:hidden">
        {hasTotals ? (
          <div className="bg-primary/5 px-4 py-3">
            <p className="text-xs font-semibold text-primary">Total ({count.format(rows.length)})</p>
            <div className="mt-1.5 grid grid-cols-2 gap-x-3 gap-y-1 text-xs">
              {columns.map((c, i) =>
                totals[i] !== null ? (
                  <div key={c.header} className="flex justify-between gap-2">
                    <span className="text-muted-foreground">{c.header}</span>
                    <span className="font-semibold tabular-nums">{formatNumber(totals[i] ?? 0, c.format)}</span>
                  </div>
                ) : null,
              )}
            </div>
          </div>
        ) : null}
        {visible.map((r, i) => (
          <div key={rowKey(r, i)} className={cn("px-4 py-3", rowClassName?.(r))}>
            {title ? <p className="break-words text-sm font-semibold">{renderCell(title, r)}</p> : null}
            {subtitle ? <p className="break-words text-xs text-muted-foreground">{renderCell(subtitle, r)}</p> : null}
            <div className="mt-2 grid grid-cols-2 gap-x-3 gap-y-1 text-xs">
              {cardFields.map((c) => (
                <div key={c.header} className="min-w-0">
                  <span className="text-muted-foreground">{c.header}: </span>
                  <span className={cn("break-words", c.value && "tabular-nums", c.mono && "font-mono")}>
                    {renderCell(c, r)}
                  </span>
                </div>
              ))}
            </div>
          </div>
        ))}
      </div>

      {rows.length > limit ? (
        <div className="flex items-center justify-between gap-2 border-t border-border px-4 py-2.5 text-xs text-muted-foreground">
          <span>
            Showing {count.format(limit)} of {count.format(rows.length)} rows (totals cover all rows; Excel has
            everything)
          </span>
          <Button type="button" variant="outline" size="sm" className="h-8" onClick={() => setLimit((n) => n + PAGE_SIZE * 5)}>
            Show more
          </Button>
        </div>
      ) : null}
    </>
  );
}

// ---------------------------------------------------------------- columns

function ApprovedBadge({ approved }: { approved: boolean }) {
  return approved ? null : (
    <span className="ml-1 rounded bg-amber-100 px-1 py-px text-[10px] font-semibold text-amber-800">UNAPPROVED</span>
  );
}

function InvoiceCell({ no, erp, approved }: { no: string; erp: string; approved: boolean }) {
  return (
    <span>
      <span className="font-mono text-xs">{no}</span>
      <ApprovedBadge approved={approved} />
      {erp && erp !== no ? <span className="block text-[11px] text-muted-foreground">ERP: {erp}</span> : null}
    </span>
  );
}

// ---------------------------------------------------------------- B2B working sheet

type B2bWorkingRow = {
  key: string;
  approved: boolean;
  cells: (string | number | null)[];
};

type B2bWorkingCol = { header: string; blue?: boolean; num?: boolean; sum?: boolean; rate?: boolean };

const B2B_WORKING_COLS: B2bWorkingCol[] = [
  { header: "CompanyName" },
  { header: "ReceiverName" },
  { header: "NewGSTNo" },
  { header: "VoucherType" },
  { header: "salesLedger" },
  { header: "InvNo" },
  { header: "InvDate" },
  { header: "BillAmount", num: true, sum: true },
  { header: "PlaceOfSupply" },
  { header: "Reverse Charge" },
  { header: "InvoiceType" },
  { header: "E-Commerce GSTIN" },
  { header: "TotalRate", num: true, rate: true },
  { header: "TotalGST", num: true, sum: true },
  { header: "REGISTER" },
  { header: "OrgInNo" },
  { header: "AccessableValue", num: true, sum: true },
  { header: "Gst Head", blue: true },
  { header: "Rate", blue: true, num: true, rate: true },
  { header: "Invoice value for Upload", blue: true, num: true, sum: true },
  { header: "Invoice Value", blue: true, num: true, sum: true },
  { header: "Taxable Value", blue: true, num: true, sum: true },
  { header: "Total GST", blue: true, num: true, sum: true },
  { header: "Other charges", blue: true, num: true, sum: true },
  { header: "IGST", blue: true, num: true, sum: true },
  { header: "CGST", blue: true, num: true, sum: true },
  { header: "SGST", blue: true, num: true, sum: true },
  { header: "TCS", blue: true, num: true, sum: true },
  { header: "Einvoice Diff", blue: true, num: true, sum: true },
  { header: "INVREC", num: true, sum: true },
  { header: "freight", num: true, sum: true },
  { header: "TCS", num: true, sum: true },
  { header: "CustomDuty", num: true, sum: true },
  { header: "TDS", num: true, sum: true },
  { header: "TotalGSTTAx", num: true, sum: true },
  { header: "beingexport" },
  { header: "ShippingBillNo" },
  { header: "ShippingBDTE" },
  { header: "PORTCode" },
  { header: "Insurance", num: true, sum: true },
  { header: "OtherDtl", num: true, sum: true },
  { header: "CFCharges", num: true, sum: true },
  { header: "EGMNumber" },
  { header: "EGMdt" },
];

const round2 = (v: number) => Math.round((v + Number.EPSILON) * 100) / 100;

const EINVOICE_HEAD_CLASS =
  "sticky right-0 whitespace-nowrap border border-border bg-[#00B0F0] px-2 py-1.5 text-left font-semibold text-black";
const EINVOICE_CELL_CLASS = "sticky right-0 whitespace-nowrap border border-border bg-background px-2 py-1";

/** E-invoice result per row. The difference is returned once per document, so column totals stay right. */
function einvoiceLookup(data: EInvoiceCompare | undefined) {
  const seen = new Set<string>();
  return (key: string): { result: EInvoiceRow | null; diff: number | null } => {
    const result = data?.hasFile ? (data.rows[key] ?? null) : null;
    if (!result || seen.has(key)) return { result, diff: null };
    seen.add(key);
    return { result, diff: result.taxableDiff };
  };
}

function buildB2bWorkingRows(
  rows: Gstr1B2bRow[],
  einvoices?: EInvoiceCompare,
): (B2bWorkingRow & { einvoice: EInvoiceRow | null })[] {
  const einvoiceOf = einvoiceLookup(einvoices);
  const billOf = (r: Gstr1B2bRow) => r.taxable + r.igst + r.cgst + r.sgst + r.tcs + r.otherCharges;
  const invKey = (r: Gstr1B2bRow) => `${r.company}|${r.invoiceNo}`;
  const uploadByInv = new Map<string, number>();
  for (const r of rows) uploadByInv.set(invKey(r), (uploadByInv.get(invKey(r)) ?? 0) + billOf(r));

  return rows.map((r, i) => {
    const org = r.erpInvoiceNo || r.invoiceNo;
    const bill = round2(billOf(r));
    const taxable = r.taxable;
    const totalGst = round2((taxable * r.rate) / 100);
    const isIgst = r.igst > 0;
    const isLocal = !isIgst && (r.cgst > 0 || r.sgst > 0);
    const igst = isIgst ? totalGst : 0;
    const cgst = isLocal ? round2(totalGst / 2) : 0;
    const sgst = cgst;
    const invoiceValue = round2(taxable + totalGst + r.otherCharges + r.tcs);
    const einvoice = einvoiceOf(einvoiceKey("b2b", r.company, r.invoiceNo, r.erpInvoiceNo));
    return {
      einvoice: einvoice.result,
      key: `${invKey(r)}|${r.rate}|${i}`,
      approved: r.approved,
      cells: [
        r.company,
        r.receiverName,
        r.gstin,
        r.voucherType,
        r.salesLedger,
        r.invoiceNo,
        fmtDate(r.invoiceDate),
        bill,
        r.placeOfSupply,
        r.reverseCharge || "N",
        r.invoiceType.toUpperCase().startsWith("SEZ") ? "SEZ" : "Regular",
        "",
        r.rate,
        taxable,
        "B2B",
        org,
        taxable,
        r.invoiceType,
        r.rate,
        round2(uploadByInv.get(invKey(r)) ?? bill),
        invoiceValue,
        taxable,
        totalGst,
        r.otherCharges,
        igst,
        cgst,
        sgst,
        r.tcs,
        einvoice.diff,
        0,
        0,
        r.tcs,
        0,
        0,
        round2(r.igst + r.cgst + r.sgst),
        /without payment/i.test(r.invoiceType) ? "LUT Bond No" : "",
        "",
        "",
        "",
        0,
        0,
        0,
        "",
        "",
      ],
    };
  });
}

function B2bWorkingTable({ rows, einvoices }: { rows: Gstr1B2bRow[]; einvoices?: EInvoiceCompare }) {
  const checked = !!einvoices?.hasFile;
  const [limit, setLimit] = useState(PAGE_SIZE);
  const data = useMemo(() => buildB2bWorkingRows(rows, einvoices), [rows, einvoices]);
  const uniqueInvoices = useMemo(
    () => new Set(rows.map((r) => `${r.company}|${r.invoiceNo}`)).size,
    [rows],
  );
  const totals = useMemo(
    () =>
      B2B_WORKING_COLS.map((c, i) =>
        c.sum ? round2(data.reduce((s, r) => s + (typeof r.cells[i] === "number" ? (r.cells[i] as number) : 0), 0)) : null,
      ),
    [data],
  );
  const fmt = (v: string | number | null, c: B2bWorkingCol) =>
    typeof v === "number" ? (c.rate ? qty.format(v) : money.format(v)) : (v ?? "");

  return (
    <div className="space-y-3 p-3">
      <table className="text-sm">
        <tbody>
          <tr>
            <td className="pr-3" />
            <td className="pr-6 font-semibold">Total Invoices</td>
            <td className="text-right font-semibold tabular-nums">{count.format(rows.length)}</td>
          </tr>
          <tr>
            <td className="pr-3 font-semibold">LESS:</td>
            <td className="pr-6">Duplicate Invoices (Double Rate)</td>
            <td className="text-right tabular-nums">{count.format(rows.length - uniqueInvoices)}</td>
          </tr>
          <tr>
            <td />
            <td />
            <td className="border-b-4 border-double border-t border-foreground text-right font-semibold tabular-nums">
              {count.format(uniqueInvoices)}
            </td>
          </tr>
        </tbody>
      </table>

      <div className="max-h-[70vh] overflow-auto rounded-md border border-border">
        <table className="min-w-max border-collapse text-xs">
          <thead className="sticky top-0 z-10">
            <tr className="bg-sky-50 font-semibold dark:bg-sky-950/40">
              {B2B_WORKING_COLS.map((c, i) => (
                <td key={`t${i}`} className="whitespace-nowrap border border-border px-2 py-1 text-right tabular-nums">
                  {totals[i] !== null && (checked || c.header !== "Einvoice Diff") ? money.format(totals[i] ?? 0) : ""}
                </td>
              ))}
              {checked ? <td className="border border-border" /> : null}
            </tr>
            <tr>
              {B2B_WORKING_COLS.map((c, i) => (
                <th
                  key={`h${i}`}
                  className={cn(
                    "whitespace-nowrap border border-border px-2 py-1.5 text-left font-semibold",
                    c.blue ? "bg-[#00B0F0] text-black" : "bg-background",
                  )}
                >
                  {c.header}
                </th>
              ))}
              {checked ? <th className={EINVOICE_HEAD_CLASS}>E-invoice</th> : null}
            </tr>
          </thead>
          <tbody>
            {data.slice(0, limit).map((r) => (
              <tr key={r.key} className={cn("hover:bg-muted/40", !r.approved && "bg-amber-50/60")}>
                {B2B_WORKING_COLS.map((c, i) => (
                  <td
                    key={i}
                    className={cn(
                      "whitespace-nowrap border border-border px-2 py-1",
                      c.num && "text-right tabular-nums",
                      (c.header === "InvNo" || c.header === "Einvoice Diff") && einvoiceTone(r.einvoice),
                    )}
                  >
                    {fmt(r.cells[i], c)}
                  </td>
                ))}
                {checked ? (
                  <td className={cn(EINVOICE_CELL_CLASS, einvoiceTone(r.einvoice))}>
                    <EInvoiceCell row={r.einvoice} />
                  </td>
                ) : null}
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {data.length > limit ? (
        <div className="flex items-center justify-between gap-2 text-xs text-muted-foreground">
          <span>
            Showing {count.format(limit)} of {count.format(data.length)} rows (totals cover all rows; Excel has everything)
          </span>
          <Button type="button" variant="outline" size="sm" className="h-8" onClick={() => setLimit((n) => n + PAGE_SIZE * 5)}>
            Show more
          </Button>
        </div>
      ) : null}
    </div>
  );
}

function CdnrWorkingTable({ rows, einvoices }: { rows: Gstr1NoteRow[]; einvoices?: EInvoiceCompare }) {
  const checked = !!einvoices?.hasFile;
  const hasIgst = useMemo(() => rows.some((r) => r.igst !== 0), [rows]);
  const cols = useMemo(() => {
    const base: { header: string; num?: boolean; rate?: boolean }[] = [
      { header: "companyname" },
      { header: "partyname" },
      { header: "newgstno" },
      { header: "Type" },
      { header: "debitnotenumber" },
      { header: "dsysdate" },
      { header: "Statename" },
      { header: "BillAmount", num: true },
    ];
    if (hasIgst) base.push({ header: "IGST Output A/c", num: true });
    base.push(
      { header: "CGST Output A/c", num: true },
      { header: "SGST Output A/c", num: true },
      { header: "TOTALRATE", num: true, rate: true },
      { header: "totalDebitAmt", num: true },
    );
    return base;
  }, [hasIgst]);

  const data = useMemo(
    () =>
      rows.map((r, i) => {
        const sign = r.noteType.toUpperCase() === "C" ? -1 : 1;
        const stateName = r.placeOfSupply.includes("-")
          ? r.placeOfSupply.slice(r.placeOfSupply.indexOf("-") + 1).trim()
          : r.placeOfSupply;
        const totalAmt = round2(r.taxable + r.igst + r.cgst + r.sgst);
        const cells: (string | number)[] = [
          r.company,
          r.receiverName,
          r.gstin,
          sign < 0 ? "Credit Note" : "Debit Note",
          r.erpNoteNo || r.noteNo,
          fmtDate(r.noteDate),
          stateName,
          round2(sign * r.taxable),
        ];
        if (hasIgst) cells.push(round2(sign * r.igst));
        cells.push(round2(sign * r.cgst), round2(sign * r.sgst), sign * r.rate, round2(sign * totalAmt));
        const einvoice = einvoices?.hasFile
          ? (einvoices.rows[einvoiceKey("cdnr", r.company, r.noteNo, r.erpNoteNo, r.noteType)] ?? null)
          : null;
        return {
          key: `${r.company}|${r.noteType}|${r.erpNoteNo || r.noteNo}|${r.rate}|${i}`,
          approved: r.approved,
          cells,
          einvoice,
        };
      }),
    [rows, hasIgst, einvoices],
  );

  const totals = useMemo(
    () =>
      cols.map((c, i) =>
        c.num ? round2(data.reduce((s, r) => s + (typeof r.cells[i] === "number" ? (r.cells[i] as number) : 0), 0)) : null,
      ),
    [cols, data],
  );

  return (
    <div className="p-3">
      <div className="max-h-[70vh] overflow-auto rounded-md border border-border">
        <table className="min-w-max border-collapse text-xs">
          <thead className="sticky top-0 z-10 bg-background">
            <tr>
              {cols.map((c) => (
                <th key={c.header} className="whitespace-nowrap border border-border px-2 py-1.5 text-left font-semibold">
                  {c.header}
                </th>
              ))}
              {checked ? <th className={EINVOICE_HEAD_CLASS}>E-invoice</th> : null}
            </tr>
          </thead>
          <tbody>
            {data.map((r) => (
              <tr key={r.key} className={cn("hover:bg-muted/40", !r.approved && "bg-amber-50/60")}>
                {cols.map((c, i) => (
                  <td
                    key={c.header}
                    className={cn(
                      "whitespace-nowrap border border-border px-2 py-1",
                      c.num && "text-right tabular-nums",
                      c.header === "debitnotenumber" && einvoiceTone(r.einvoice),
                    )}
                  >
                    {typeof r.cells[i] === "number"
                      ? c.rate
                        ? qty.format(r.cells[i] as number)
                        : money.format(r.cells[i] as number)
                      : r.cells[i]}
                  </td>
                ))}
                {checked ? (
                  <td className={cn(EINVOICE_CELL_CLASS, einvoiceTone(r.einvoice))}>
                    <EInvoiceCell row={r.einvoice} />
                  </td>
                ) : null}
              </tr>
            ))}
            {data.length > 0 ? (
              <tr className="bg-primary/5 font-semibold">
                {cols.map((c, i) => (
                  <td key={c.header} className={cn("whitespace-nowrap border border-border px-2 py-1", c.num && "text-right tabular-nums")}>
                    {totals[i] !== null ? (c.rate ? qty.format(totals[i] ?? 0) : money.format(totals[i] ?? 0)) : ""}
                  </td>
                ))}
                {checked ? <td className="border border-border" /> : null}
              </tr>
            ) : null}
          </tbody>
        </table>
      </div>
    </div>
  );
}

const EXP_WORKING_COLS: B2bWorkingCol[] = [
  { header: "Export Type" },
  { header: "PartyName" },
  { header: "Invoice Number" },
  { header: "Invoice date" },
  { header: "Invoice Number As Per SB", blue: true },
  { header: "Invoice Date As Per SB", blue: true },
  { header: "Invoice Value", num: true, sum: true },
  { header: "Invoice Value As per SB", blue: true, num: true, sum: true },
  { header: "Port Code" },
  { header: "Shipping Bill Number" },
  { header: "Shipping Bill Date" },
  { header: "Rate", num: true, rate: true },
  { header: "Taxable Value", num: true, sum: true },
  { header: "Einvoice Diff", blue: true, num: true, sum: true },
  { header: "Being Export" },
  { header: "Freight", num: true },
  { header: "Insurance", num: true },
  { header: "TCS", num: true },
  { header: "GST Amt", num: true, sum: true },
  { header: "GST Amt As Per SB", blue: true, num: true, sum: true },
  { header: "C&F Export", num: true, sum: true },
  { header: "Other Dtls", num: true },
  { header: "EGM Number", blue: true },
  { header: "EGM Date", blue: true },
  { header: "FOB VALUE", blue: true, num: true, sum: true },
  { header: "Diff.", blue: true, num: true, sum: true },
];

function ExpWorkingTable({ rows, einvoices }: { rows: Gstr1ExpRow[]; einvoices?: EInvoiceCompare }) {
  const checked = !!einvoices?.hasFile;
  const data = useMemo(
    () => {
      const einvoiceOf = einvoiceLookup(einvoices);
      return rows.map((r, i) => {
        const einvoice = einvoiceOf(einvoiceKey("exp", r.company, r.invoiceNo, r.erpInvoiceNo));
        const invAsPerSb = round2(r.invoiceValue + r.igst);
        const cfExport = Math.max(0, round2(r.invoiceValue - r.taxable - r.igst));
        const fob = r.fob ?? null;
        const diff = fob !== null ? round2(fob - r.taxable) : null;
        return {
          key: `${r.company}|${r.invoiceNo}|${r.rate}|${i}`,
          approved: r.approved,
          einvoice: einvoice.result,
          cells: [
            r.exportType,
            r.receiverName,
            r.invoiceNo,
            fmtDate(r.invoiceDate),
            r.icegateInvoiceNo || "",
            fmtDate(r.icegateInvoiceDate),
            r.invoiceValue,
            invAsPerSb,
            r.portCode,
            r.shippingBillNo,
            fmtDate(r.shippingBillDate),
            r.rate,
            r.taxable,
            einvoice.diff,
            "",
            0,
            0,
            0,
            r.igst,
            r.icegateIgst ?? null,
            cfExport,
            0,
            r.egmNo,
            fmtDate(r.egmDate),
            fob,
            diff,
          ] as (string | number | null)[],
        };
      });
    },
    [rows, einvoices],
  );

  const totals = useMemo(
    () =>
      EXP_WORKING_COLS.map((c, i) =>
        c.sum ? round2(data.reduce((s, r) => s + (typeof r.cells[i] === "number" ? (r.cells[i] as number) : 0), 0)) : null,
      ),
    [data],
  );

  return (
    <div className="p-3">
      <div className="max-h-[70vh] overflow-auto rounded-md border border-border">
        <table className="min-w-max border-collapse text-xs">
          <thead className="sticky top-0 z-10">
            <tr className="bg-sky-50 font-semibold dark:bg-sky-950/40">
              {EXP_WORKING_COLS.map((c, i) => (
                <td key={`t${i}`} className="whitespace-nowrap border border-border px-2 py-1 text-right tabular-nums">
                  {totals[i] !== null && (checked || c.header !== "Einvoice Diff") ? money.format(totals[i] ?? 0) : ""}
                </td>
              ))}
              {checked ? <td className="border border-border" /> : null}
            </tr>
            <tr>
              {EXP_WORKING_COLS.map((c, i) => (
                <th
                  key={`h${i}`}
                  className={cn(
                    "whitespace-nowrap border border-border px-2 py-1.5 text-left font-semibold",
                    c.blue ? "bg-[#00B0F0] text-black" : "bg-background",
                  )}
                >
                  {c.header}
                </th>
              ))}
              {checked ? <th className={EINVOICE_HEAD_CLASS}>E-invoice</th> : null}
            </tr>
          </thead>
          <tbody>
            {data.map((r) => (
              <tr key={r.key} className={cn("hover:bg-muted/40", !r.approved && "bg-amber-50/60")}>
                {EXP_WORKING_COLS.map((c, i) => (
                  <td
                    key={i}
                    className={cn(
                      "whitespace-nowrap border border-border px-2 py-1",
                      c.num && "text-right tabular-nums",
                      (c.header === "Invoice Number" || c.header === "Einvoice Diff") && einvoiceTone(r.einvoice),
                    )}
                  >
                    {typeof r.cells[i] === "number"
                      ? c.rate
                        ? qty.format(r.cells[i] as number)
                        : money.format(r.cells[i] as number)
                      : (r.cells[i] ?? "")}
                  </td>
                ))}
                {checked ? (
                  <td className={cn(EINVOICE_CELL_CLASS, einvoiceTone(r.einvoice))}>
                    <EInvoiceCell row={r.einvoice} />
                  </td>
                ) : null}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

const b2clColumns: Column<Gstr1B2clRow>[] = [
  { header: "Receiver", role: "title", cell: (r) => r.receiverName },
  { header: "Invoice", role: "subtitle", cell: (r) => <InvoiceCell no={r.invoiceNo} erp={r.erpInvoiceNo} approved={r.approved} /> },
  { header: "Date", cell: (r) => fmtDate(r.invoiceDate), className: "whitespace-nowrap" },
  { header: "POS", cell: (r) => r.placeOfSupply },
  { header: "Invoice value", value: (r) => r.invoiceValue },
  { header: "Rate", value: (r) => r.rate, format: "rate" },
  { header: "Taxable", value: (r) => r.taxable, sum: true },
  { header: "IGST", value: (r) => r.igst, sum: true },
];

const b2csColumns: Column<Gstr1B2csRow>[] = [
  { header: "Place of supply", role: "title", cell: (r) => r.placeOfSupply },
  { header: "Type", role: "subtitle", cell: (r) => r.type },
  { header: "Rate", value: (r) => r.rate, format: "rate" },
  { header: "Documents", value: (r) => r.documents, format: "count" },
  { header: "Taxable", value: (r) => r.taxable, sum: true },
  { header: "IGST", value: (r) => r.igst, sum: true },
  { header: "CGST", value: (r) => r.cgst, sum: true },
  { header: "SGST", value: (r) => r.sgst, sum: true },
];

const ICEGATE_STATUS_STYLE: Record<string, string> = {
  Matched: "bg-emerald-100 text-emerald-800",
  Differences: "bg-amber-100 text-amber-800",
  "Not in ICEGATE": "bg-red-100 text-red-800",
  "No ICEGATE data": "bg-muted text-muted-foreground",
};

function IcegateStatusCell({ row }: { row: Gstr1ExpRow }) {
  if (!row.icegateStatus) return null;
  return (
    <span className="block min-w-[9rem]">
      <span
        className={cn(
          "whitespace-nowrap rounded px-1.5 py-px text-[10px] font-semibold",
          ICEGATE_STATUS_STYLE[row.icegateStatus] ?? "bg-muted",
        )}
      >
        {row.icegateStatus}
      </span>
      {row.icegateNote ? <span className="mt-0.5 block text-[11px] text-amber-800">{row.icegateNote}</span> : null}
    </span>
  );
}

function hasIcegateMatch(r: Gstr1ExpRow): boolean {
  return r.icegateStatus === "Matched" || r.icegateStatus === "Differences";
}

function optionalMoney(v: number | null | undefined, missing = "—"): ReactNode {
  return v === null || v === undefined ? <span className="text-muted-foreground">{missing}</span> : fmtMoney(v);
}

const expColumns: Column<Gstr1ExpRow>[] = [
  { header: "Invoice", role: "title", cell: (r) => <InvoiceCell no={r.invoiceNo} erp={r.erpInvoiceNo} approved={r.approved} /> },
  { header: "Buyer", role: "subtitle", cell: (r) => r.receiverName },
  { header: "Date", cell: (r) => fmtDate(r.invoiceDate), className: "whitespace-nowrap" },
  { header: "Type", cell: (r) => r.exportType },
  { header: "Port", mono: true, cell: (r) => r.portCode || <span className="text-amber-700">—</span> },
  {
    header: "Shipping Bill No",
    cell: (r) =>
      r.shippingBillNo ? (
        <span className="whitespace-nowrap">
          {r.shippingBillNo}
          {r.filledFromIcegate ? (
            <span className="ml-1 rounded bg-sky-100 px-1 py-px text-[10px] font-semibold text-sky-800">ICEGATE</span>
          ) : null}
        </span>
      ) : (
        <span className="text-amber-700">—</span>
      ),
  },
  {
    header: "Shipping Bill Date",
    className: "whitespace-nowrap",
    cell: (r) => (r.shippingBillDate ? fmtDate(r.shippingBillDate) : <span className="text-amber-700">—</span>),
  },
  { header: "Invoice value", value: (r) => r.invoiceValue },
  { header: "Rate", value: (r) => r.rate, format: "rate" },
  { header: "Taxable", value: (r) => r.taxable, sum: true },
  { header: "IGST", value: (r) => r.igst, sum: true },
  { header: "FOB (ICEGATE)", value: (r) => r.fob ?? 0, cell: (r) => optionalMoney(r.fob), sum: true },
  {
    header: "IGST paid (ICEGATE)",
    value: (r) => r.icegateIgst ?? 0,
    cell: (r) => optionalMoney(r.icegateIgst, r.icegateInvoiceNo ? "not paid" : "—"),
    sum: true,
  },
  {
    header: "EGM No",
    className: "whitespace-nowrap",
    cell: (r) => r.egmNo || (hasIcegateMatch(r) ? <span className="text-muted-foreground">pending</span> : null),
  },
  {
    header: "EGM Date",
    className: "whitespace-nowrap",
    cell: (r) =>
      r.egmDate ? fmtDate(r.egmDate) : hasIcegateMatch(r) ? <span className="text-muted-foreground">pending</span> : null,
  },
  { header: "ICEGATE Invoice No", mono: true, className: "whitespace-nowrap", cell: (r) => r.icegateInvoiceNo },
  {
    header: "ICEGATE Invoice Date",
    className: "whitespace-nowrap",
    cell: (r) => (r.icegateInvoiceDate ? fmtDate(r.icegateInvoiceDate) : null),
  },
  { header: "ICEGATE match", cell: (r) => <IcegateStatusCell row={r} /> },
];

const icegateExtraColumns: Column<Gstr1IcegateExtra>[] = [
  { header: "Shipping Bill No", role: "title", mono: true, cell: (r) => r.shippingBillNo },
  { header: "Company", role: "subtitle", cell: (r) => r.company || `ICEGATE: ${r.companyLabel}` },
  { header: "Shipping Bill Date", className: "whitespace-nowrap", cell: (r) => fmtDate(r.shippingBillDate) },
  { header: "Port", mono: true, cell: (r) => r.portCode },
  { header: "Invoice No", mono: true, className: "whitespace-nowrap", cell: (r) => r.invoiceNo || "—" },
  { header: "Invoice Date", className: "whitespace-nowrap", cell: (r) => fmtDate(r.invoiceDate) },
  { header: "EGM No", className: "whitespace-nowrap", cell: (r) => r.egmNo },
  { header: "EGM Date", className: "whitespace-nowrap", cell: (r) => fmtDate(r.egmDate) },
  { header: "FOB", value: (r) => r.fob ?? 0, cell: (r) => optionalMoney(r.fob), sum: true },
  { header: "IGST paid", value: (r) => r.igstPaid ?? 0, cell: (r) => optionalMoney(r.igstPaid, "not paid"), sum: true },
];

function IcegatePanel({
  summary,
  from,
  to,
  scope,
  includeUnapproved,
}: {
  summary: Gstr1IcegateSummary | null;
  from: string;
  to: string;
  scope: string;
  includeUnapproved: boolean;
}) {
  const queryClient = useQueryClient();
  const [busy, setBusy] = useState(false);
  const [showUploads, setShowUploads] = useState(false);
  const wasRunningRef = useRef(false);

  const statusQuery = useQuery({
    queryKey: ["icegate-status"],
    queryFn: getIcegateStatus,
    enabled: showUploads,
    staleTime: 60_000,
  });

  const fetchQuery = useQuery({
    queryKey: ["icegate-fetch-status"],
    queryFn: getIcegateFetchStatus,
    refetchInterval: (q) => (q.state.data?.running ? 2000 : false),
    staleTime: 1_000,
  });
  const progress = fetchQuery.data;
  const isRunning = Boolean(progress?.running);

  async function refreshAll() {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ["gstr1-report"] }),
      queryClient.invalidateQueries({ queryKey: ["icegate-status"] }),
    ]);
  }

  useEffect(() => {
    if (wasRunningRef.current && !isRunning) {
      void refreshAll();
      if (progress?.message) toast.success(progress.message);
    }
    wasRunningRef.current = isRunning;
  }, [isRunning]);

  async function startFetch(force = false) {
    if (busy || isRunning) return;
    setBusy(true);
    try {
      const p = await fetchIcegateFromErp(from, to, scope, includeUnapproved, force);
      queryClient.setQueryData(["icegate-fetch-status"], p);
      if (p.running) {
        toast.info(p.message);
      } else {
        toast.success(p.message);
        await refreshAll();
      }
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "ICEGATE fetch failed");
    } finally {
      setBusy(false);
    }
  }

  async function cancelFetch() {
    try {
      const p = await cancelIcegateFetch();
      queryClient.setQueryData(["icegate-fetch-status"], p);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Cancel failed");
    }
  }

  async function remove(id: string) {
    try {
      await deleteIcegateUpload(id);
      toast.success("ICEGATE batch removed");
      await refreshAll();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Remove failed");
    }
  }

  const chips = summary?.hasData
    ? [
        { label: "Matched", n: summary.matched, cls: "bg-emerald-100 text-emerald-800" },
        { label: "With differences", n: summary.withDifferences, cls: "bg-amber-100 text-amber-800" },
        { label: "Not in ICEGATE", n: summary.notInIcegate, cls: "bg-red-100 text-red-800" },
        { label: "ICEGATE only", n: summary.notInErp.length, cls: "bg-red-100 text-red-800" },
        { label: "No ICEGATE data", n: summary.noData, cls: "bg-muted text-muted-foreground" },
      ]
    : [];

  return (
    <div className="space-y-2 border-b border-border bg-sky-50/40 px-4 py-3">
      <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
        <div className="min-w-0 text-xs">
          <p className="font-semibold text-foreground">ICEGATE shipping bill check</p>
          <p className="text-muted-foreground">
            {isRunning && progress
              ? `${progress.message} (${progress.succeeded} ok${progress.failed > 0 ? `, ${progress.failed} failed` : ""})`
              : summary?.hasData
                ? `${summary.shippingBillsStored} shipping bills on file · last sync ${summary.lastFileName ?? ""}${
                    summary.lastUploadUtc ? ` on ${fmtDate(summary.lastUploadUtc)}` : ""
                  }`
                : "Click Fetch from ICEGATE to pull FOB, EGM, and SB Invoice details directly from ICEGATE in the background."}
          </p>
        </div>
        <div className="flex shrink-0 flex-wrap gap-2">
          <Button
            type="button"
            size="sm"
            className="h-8 gap-1.5"
            disabled={busy || isRunning}
            onClick={() => void startFetch(false)}
          >
            {busy || isRunning ? <Loader2 className="h-4 w-4 animate-spin" /> : <RefreshCw className="h-4 w-4" />}
            {isRunning && progress ? `Fetching ${progress.completed}/${progress.total}` : "Fetch from ICEGATE"}
          </Button>
          {isRunning ? (
            <Button type="button" variant="outline" size="sm" className="h-8" onClick={() => void cancelFetch()}>
              Cancel
            </Button>
          ) : null}
          {summary?.hasData ? (
            <Button type="button" variant="outline" size="sm" className="h-8" onClick={() => setShowUploads((v) => !v)}>
              {showUploads ? "Hide history" : "History"}
            </Button>
          ) : null}
        </div>
      </div>
      {chips.length > 0 ? (
        <div className="flex flex-wrap gap-1.5">
          {chips.map((c) => (
            <span key={c.label} className={cn("rounded-full px-2 py-0.5 text-[11px] font-medium", c.cls)}>
              {c.label}: {count.format(c.n)}
            </span>
          ))}
        </div>
      ) : null}
      {showUploads ? (
        <ul className="divide-y divide-border rounded-lg border border-border bg-card text-xs">
          {statusQuery.isLoading ? <li className="px-3 py-2 text-muted-foreground">Loading…</li> : null}
          {(statusQuery.data?.uploads ?? []).map((u) => (
            <li key={u.id} className="flex flex-wrap items-center justify-between gap-2 px-3 py-2">
              <span className="min-w-0">
                <span className="font-medium">{u.fileName}</span>
                <span className="text-muted-foreground">
                  {" "}
                  · {u.shippingBills} shipping bills · SB {fmtDate(u.firstSbDate)} – {fmtDate(u.lastSbDate)} ·{" "}
                  {u.companyLabels.join(", ")} · uploaded {fmtDate(u.uploadedAtUtc)}
                </span>
              </span>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                className="h-7 gap-1 text-destructive"
                onClick={() => void remove(u.id)}
              >
                <Trash2 className="h-3.5 w-3.5" />
                Remove
              </Button>
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}

function noteColumns(registered: boolean): Column<Gstr1NoteRow>[] {
  return [
    { header: "Party", role: "title", cell: (r) => r.receiverName },
    ...(registered ? [{ header: "GSTIN", mono: true, cell: (r: Gstr1NoteRow) => r.gstin } satisfies Column<Gstr1NoteRow>] : []),
    {
      header: "Note",
      role: "subtitle",
      cell: (r) => (
        <span>
          <span
            className={cn(
              "mr-1 rounded px-1 py-px text-[10px] font-semibold",
              r.noteType === "C" ? "bg-sky-100 text-sky-800" : "bg-violet-100 text-violet-800",
            )}
          >
            {r.noteType === "C" ? "CREDIT" : "DEBIT"}
          </span>
          <InvoiceCell no={r.noteNo} erp={r.erpNoteNo} approved={r.approved} />
        </span>
      ),
    },
    { header: "Date", cell: (r) => fmtDate(r.noteDate), className: "whitespace-nowrap" },
    {
      header: "Original invoice",
      cell: (r) =>
        r.originalInvoiceNo ? (
          <span className="whitespace-nowrap">
            <span className="font-mono text-xs">{r.originalInvoiceNo}</span>
            {r.originalInvoiceDate ? (
              <span className="text-muted-foreground"> · {fmtDate(r.originalInvoiceDate)}</span>
            ) : null}
          </span>
        ) : (
          <span className="text-amber-700">not linked</span>
        ),
    },
    { header: "Supply type", cell: (r) => r.supplyType },
    { header: "POS", cell: (r) => r.placeOfSupply, className: "whitespace-nowrap" },
    { header: "Rate", value: (r) => r.rate, format: "rate" },
    { header: "Taxable", value: (r) => r.taxable, sum: true },
    { header: "IGST", value: (r) => r.igst, sum: true },
    { header: "CGST", value: (r) => r.cgst, sum: true },
    { header: "SGST", value: (r) => r.sgst, sum: true },
  ];
}

const nilColumns: Column<Gstr1NilRow>[] = [
  { header: "Description", role: "title", cell: (r) => r.description },
  { header: "Nil rated", value: (r) => r.nilRated, sum: true },
  { header: "Exempted", value: (r) => r.exempted, sum: true },
  { header: "Non-GST", value: (r) => r.nonGst, sum: true },
];

// ---------------------------------------------------------------- HSN working

/** Click-to-edit text cell; saves on Enter or blur when the value changed, Escape cancels. */
function EditableCell({
  value,
  placeholder,
  onSave,
  className,
  inputMode,
  maxLength,
}: {
  value: string;
  placeholder?: string;
  onSave: (next: string) => Promise<void>;
  className?: string;
  inputMode?: "numeric" | "decimal" | "text";
  maxLength?: number;
}) {
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState(value);
  const [saving, setSaving] = useState(false);

  async function commit() {
    const next = draft.trim();
    if (next === value.trim()) {
      setEditing(false);
      return;
    }
    setSaving(true);
    try {
      await onSave(next);
      setEditing(false);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Save failed");
    } finally {
      setSaving(false);
    }
  }

  if (!editing) {
    return (
      <button
        type="button"
        className={cn(
          "group inline-flex w-full items-center justify-between gap-1 rounded px-1 text-left hover:bg-amber-100/70",
          className,
        )}
        onClick={() => {
          setDraft(value);
          setEditing(true);
        }}
      >
        <span className={cn(!value && "italic text-amber-700")}>{value || placeholder || "—"}</span>
        <Pencil className="h-3 w-3 shrink-0 text-muted-foreground opacity-40 group-hover:opacity-100" />
      </button>
    );
  }
  return (
    <input
      autoFocus
      disabled={saving}
      value={draft}
      maxLength={maxLength}
      inputMode={inputMode}
      placeholder={placeholder}
      onChange={(e) => setDraft(e.target.value)}
      onBlur={() => void commit()}
      onKeyDown={(e) => {
        if (e.key === "Enter") void commit();
        if (e.key === "Escape") setEditing(false);
      }}
      className={cn("h-6 w-full min-w-[5rem] rounded border border-ring bg-background px-1 text-xs outline-none", className)}
    />
  );
}

type HsnWorkingCol = { header: string; blue?: boolean; num?: boolean; sum?: boolean; rate?: boolean; qty?: boolean };

const HSN_WORKING_COLS: HsnWorkingCol[] = [
  { header: "HSN" },
  { header: "InvNo" },
  { header: "InvDate" },
  { header: "salesLedger" },
  { header: "Commodity" },
  { header: "Description", blue: true },
  { header: "RowNum", num: true },
  { header: "per" },
  { header: "Qty", num: true, sum: true, qty: true },
  { header: "BillAMount", num: true, sum: true },
  { header: "TaxableValue", num: true, sum: true },
  { header: "Gst Head", blue: true },
  { header: "TB Head", blue: true },
  { header: "Rate 1", blue: true, num: true, rate: true },
  { header: "Invoice Value", blue: true, num: true, sum: true },
  { header: "Taxable Value", blue: true, num: true, sum: true },
  { header: "Total GST", blue: true, num: true, sum: true },
  { header: "Other Charges", blue: true, num: true, sum: true },
  { header: "TCS", blue: true, num: true, sum: true },
  { header: "CGSTAmount", num: true, sum: true },
  { header: "SGSTAmount", num: true, sum: true },
  { header: "IGSTAmount", num: true, sum: true },
  { header: "CompanyName" },
  { header: "TotalGSTRate", num: true, rate: true },
];

function hsnLineCells(r: Gstr1HsnLine): (string | number)[] {
  const totalGst = round2(r.cgst + r.sgst + r.igst);
  return [
    r.hsn,
    r.invoiceNo,
    fmtDate(r.invoiceDate),
    r.salesLedger,
    r.commodity,
    r.description,
    r.rowNum,
    r.uqc,
    r.quantity,
    r.billAmount,
    r.taxable,
    r.gstHead,
    r.salesLedger,
    r.taxable !== 0 ? round2((totalGst / r.taxable) * 100) : 0,
    round2(r.taxable + totalGst + r.otherCharges + r.tcs),
    r.taxable,
    totalGst,
    r.otherCharges,
    r.tcs,
    r.cgst,
    r.sgst,
    r.igst,
    r.company,
    r.rate,
  ];
}

function HsnWorkingTable({ rows }: { rows: Gstr1HsnLine[] }) {
  const queryClient = useQueryClient();
  const [onlyNotes, setOnlyNotes] = useState(false);
  const [limit, setLimit] = useState(PAGE_SIZE);
  const noteCount = useMemo(() => rows.filter((r) => r.editable).length, [rows]);
  const blankNoteHsn = useMemo(() => rows.filter((r) => r.editable && !r.hsn).length, [rows]);
  const visibleRows = useMemo(() => (onlyNotes ? rows.filter((r) => r.editable) : rows), [rows, onlyNotes]);
  const cells = useMemo(() => visibleRows.map(hsnLineCells), [visibleRows]);
  const totals = useMemo(
    () =>
      HSN_WORKING_COLS.map((c, i) =>
        c.sum ? round2(cells.reduce((s, row) => s + (typeof row[i] === "number" ? (row[i] as number) : 0), 0)) : null,
      ),
    [cells],
  );

  async function save(key: string, field: HsnOverrideField, value: string) {
    await saveHsnLineOverride(key, field, value);
    await queryClient.invalidateQueries({ queryKey: ["gstr1-report"] });
  }

  const fmt = (v: string | number, c: HsnWorkingCol) =>
    typeof v === "number" ? (c.rate || c.qty ? qty.format(v) : c.header === "RowNum" ? String(v) : money.format(v)) : v;

  return (
    <div className="space-y-2 p-3">
      <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
        <p className="text-muted-foreground">
          <Lock className="mr-1 inline h-3 w-3" />
          Invoice lines are locked to ERP. Credit / debit note lines (yellow) are editable — HSN, Description, per and Qty
          changes flow into HSN B2B and HSN B2C.
          {blankNoteHsn > 0 ? (
            <span className="ml-1 font-semibold text-amber-700">{blankNoteHsn} note line(s) have no HSN.</span>
          ) : null}
        </p>
        <Button
          type="button"
          variant={onlyNotes ? "default" : "outline"}
          size="sm"
          className="h-8"
          onClick={() => setOnlyNotes((v) => !v)}
        >
          {onlyNotes ? "Show all lines" : `Only CN / DN (${count.format(noteCount)})`}
        </Button>
      </div>
      <div className="max-h-[70vh] overflow-auto rounded-md border border-border">
        <table className="min-w-max border-collapse text-xs">
          <thead className="sticky top-0 z-10">
            <tr className="bg-sky-50 font-semibold dark:bg-sky-950/40">
              <td className="border border-border px-2 py-1" />
              {HSN_WORKING_COLS.map((c, i) => (
                <td key={`t${i}`} className="whitespace-nowrap border border-border px-2 py-1 text-right tabular-nums">
                  {totals[i] !== null ? (c.qty ? qty.format(totals[i] ?? 0) : money.format(totals[i] ?? 0)) : ""}
                </td>
              ))}
            </tr>
            <tr>
              <th className="border border-border bg-background px-2 py-1.5" />
              {HSN_WORKING_COLS.map((c, i) => (
                <th
                  key={`h${i}`}
                  className={cn(
                    "whitespace-nowrap border border-border px-2 py-1.5 text-left font-semibold",
                    c.blue ? "bg-[#00B0F0] text-black" : "bg-background",
                  )}
                >
                  {c.header}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {visibleRows.slice(0, limit).map((r, ri) => {
              const rowCells = cells[ri];
              return (
                <tr
                  key={r.key || `${r.company}|${r.invoiceNo}|${r.rowNum}|${ri}`}
                  className={cn(r.editable ? "bg-amber-50 dark:bg-amber-950/30" : "hover:bg-muted/40")}
                >
                  <td className="whitespace-nowrap border border-border px-1 py-1 text-center">
                    {r.editable ? (
                      r.overridden ? (
                        <button
                          type="button"
                          title="Reset to ERP values"
                          className="rounded p-0.5 text-muted-foreground hover:bg-amber-100 hover:text-foreground"
                          onClick={() =>
                            void save(r.key, "reset", "").catch((e) =>
                              toast.error(e instanceof Error ? e.message : "Reset failed"),
                            )
                          }
                        >
                          <RotateCcw className="h-3 w-3" />
                        </button>
                      ) : null
                    ) : (
                      <Lock className="mx-auto h-3 w-3 text-muted-foreground/50" />
                    )}
                  </td>
                  {HSN_WORKING_COLS.map((c, i) => {
                    const base = cn("whitespace-nowrap border border-border px-2 py-1", c.num && "text-right tabular-nums");
                    if (r.editable && c.header === "HSN") {
                      return (
                        <td key={i} className={cn(base, "min-w-[8rem] font-mono")}>
                          <div className="flex items-center gap-1">
                            <EditableCell
                              value={r.hsn}
                              placeholder="blank"
                              inputMode="numeric"
                              maxLength={8}
                              onSave={(v) => save(r.key, "hsn", v)}
                            />
                            {!r.hsn && r.suggestedHsn ? (
                              <button
                                type="button"
                                title="Use the HSN of the original invoice"
                                className="shrink-0 rounded bg-sky-100 px-1 text-[10px] font-medium text-sky-800 hover:bg-sky-200"
                                onClick={() =>
                                  void save(r.key, "hsn", r.suggestedHsn).catch((e) =>
                                    toast.error(e instanceof Error ? e.message : "Save failed"),
                                  )
                                }
                              >
                                use {r.suggestedHsn}
                              </button>
                            ) : null}
                          </div>
                        </td>
                      );
                    }
                    if (c.header === "Description" && (r.hsn || r.editable)) {
                      return (
                        <td key={i} className={cn(base, "min-w-[10rem]")}>
                          <EditableCell
                            value={r.description}
                            maxLength={30}
                            onSave={async (v) => {
                              if (r.hsn) {
                                await saveHsnDescription(r.hsn, v);
                                await queryClient.invalidateQueries({ queryKey: ["gstr1-report"] });
                                toast.success(
                                  v ? `Description for ${r.hsn} saved for all months` : `Description for ${r.hsn} reset`,
                                );
                              } else {
                                await save(r.key, "description", v);
                              }
                            }}
                          />
                        </td>
                      );
                    }
                    if (r.editable && c.header === "per") {
                      return (
                        <td key={i} className={cn(base, "min-w-[6rem]")}>
                          <EditableCell value={r.uqc} onSave={(v) => save(r.key, "uqc", v)} />
                        </td>
                      );
                    }
                    if (r.editable && c.header === "Qty") {
                      return (
                        <td key={i} className={cn(base, "min-w-[6rem]")}>
                          <EditableCell
                            value={r.quantity ? String(Math.abs(r.quantity)) : ""}
                            placeholder="0"
                            inputMode="decimal"
                            className="justify-end text-right"
                            onSave={(v) => save(r.key, "qty", v)}
                          />
                        </td>
                      );
                    }
                    return (
                      <td key={i} className={cn(base, c.header === "HSN" && "font-mono")}>
                        {fmt(rowCells[i], c)}
                      </td>
                    );
                  })}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      {visibleRows.length > limit ? (
        <div className="flex items-center justify-between gap-2 text-xs text-muted-foreground">
          <span>
            Showing {count.format(limit)} of {count.format(visibleRows.length)} lines (totals cover all lines)
          </span>
          <Button type="button" variant="outline" size="sm" className="h-8" onClick={() => setLimit((n) => n + PAGE_SIZE * 5)}>
            Show more
          </Button>
        </div>
      ) : null}
    </div>
  );
}

/** Pivot as in the working (HSN, Description, per, rate); Description is editable and remembered per HSN. */
function HsnPivotTable({ rows }: { rows: Gstr1HsnRow[] }) {
  const queryClient = useQueryClient();
  const totals = useMemo(
    () => ({
      qty: rows.reduce((s, r) => s + r.quantity, 0),
      value: rows.reduce((s, r) => s + r.totalValue, 0),
      taxable: rows.reduce((s, r) => s + r.taxable, 0),
      igst: rows.reduce((s, r) => s + r.igst, 0),
      cgst: rows.reduce((s, r) => s + r.cgst, 0),
      sgst: rows.reduce((s, r) => s + r.sgst, 0),
    }),
    [rows],
  );

  async function saveDescription(hsn: string, description: string) {
    await saveHsnDescription(hsn, description);
    await queryClient.invalidateQueries({ queryKey: ["gstr1-report"] });
    toast.success(description ? `Description for ${hsn} saved for all months` : `Description for ${hsn} reset`);
  }

  const th = "whitespace-nowrap border border-border bg-muted px-2 py-1.5 text-left font-semibold";
  const td = "whitespace-nowrap border border-border px-2 py-1";
  const num = cn(td, "text-right tabular-nums");
  return (
    <div className="space-y-2 p-3">
      <p className="text-xs text-muted-foreground">
        Click a Description to set the 30-character GST name for that HSN — it is remembered for every month.
      </p>
      <div className="max-h-[70vh] overflow-auto rounded-md border border-border">
        <table className="min-w-max border-collapse text-xs">
          <thead className="sticky top-0 z-10">
            <tr>
              {["HSN", "Description", "per", "TotalGSTRate", "Sum of Qty", "Sum of Invoice Value", "Sum of Taxable Value",
                "Sum of IGSTAmount", "Sum of CGSTAmount", "Sum of SGSTAmount"].map((h) => (
                <th key={h} className={th}>
                  {h}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {rows.map((r, i) => (
              <tr key={`${r.hsn}|${r.uqc}|${r.rate}|${i}`} className="hover:bg-muted/40">
                <td className={cn(td, "font-mono")}>{r.hsn || <span className="italic text-amber-700">blank</span>}</td>
                <td className={cn(td, "min-w-[12rem]")}>
                  {r.hsn ? (
                    <EditableCell value={r.description} maxLength={30} onSave={(v) => saveDescription(r.hsn, v)} />
                  ) : (
                    r.description
                  )}
                </td>
                <td className={td}>{r.uqc}</td>
                <td className={num}>{qty.format(r.rate)}</td>
                <td className={num}>{qty.format(r.quantity)}</td>
                <td className={num}>{money.format(r.totalValue)}</td>
                <td className={num}>{money.format(r.taxable)}</td>
                <td className={num}>{money.format(r.igst)}</td>
                <td className={num}>{money.format(r.cgst)}</td>
                <td className={num}>{money.format(r.sgst)}</td>
              </tr>
            ))}
            <tr className="bg-primary/5 font-semibold">
              <td className={td}>Grand Total</td>
              <td className={td} />
              <td className={td} />
              <td className={td} />
              <td className={num}>{qty.format(totals.qty)}</td>
              <td className={num}>{money.format(totals.value)}</td>
              <td className={num}>{money.format(totals.taxable)}</td>
              <td className={num}>{money.format(totals.igst)}</td>
              <td className={num}>{money.format(totals.cgst)}</td>
              <td className={num}>{money.format(totals.sgst)}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  );
}

const salesRegisterColumns: Column<Gstr1SalesRegisterRow>[] = [
  { header: "Sales Ledger", role: "title", className: "min-w-[12rem]", cell: (r) => r.salesLedger },
  { header: "Voucher Type", className: "whitespace-nowrap", cell: (r) => r.voucherType },
  { header: "Invoice", mono: true, role: "subtitle", cell: (r) => r.invoiceNo },
  { header: "Date", className: "whitespace-nowrap", cell: (r) => fmtDate(r.invoiceDate) },
  { header: "Party", className: "min-w-[12rem]", cell: (r) => r.party },
  { header: "GSTIN", mono: true, cell: (r) => r.gstin },
  { header: "POS", className: "whitespace-nowrap", cell: (r) => r.placeOfSupply },
  { header: "HSN", mono: true, cell: (r) => r.hsn },
  { header: "Commodity", className: "min-w-[10rem]", cell: (r) => r.commodity },
  { header: "Qty", value: (r) => r.quantity, format: "qty" },
  { header: "UQC", cell: (r) => r.uqc },
  { header: "Rate", value: (r) => r.rate, format: "rate" },
  { header: "Value", value: (r) => r.value, sum: true },
  { header: "IGST", value: (r) => r.igst, sum: true },
  { header: "CGST", value: (r) => r.cgst, sum: true },
  { header: "SGST", value: (r) => r.sgst, sum: true },
  { header: "TCS", value: (r) => r.tcs, sum: true },
  { header: "Other charges", value: (r) => r.otherCharges, sum: true },
  { header: "GrossAmount", value: (r) => r.grossAmount, sum: true },
  {
    header: "GSTR-1",
    className: "whitespace-nowrap",
    cell: (r) =>
      r.gstr1Status === "In GSTR-1" ? (
        <span className="text-emerald-700">In GSTR-1</span>
      ) : (
        <span className="text-amber-700">{r.gstr1Status}</span>
      ),
  },
];

type TbTotals = Pick<
  Gstr1TrialBalanceRow,
  "openingDebit" | "openingCredit" | "debit" | "credit" | "closingDebit" | "closingCredit"
>;

const TB_AMOUNTS: { key: keyof TbTotals; label: string }[] = [
  { key: "openingDebit", label: "Opening Dr" },
  { key: "openingCredit", label: "Opening Cr" },
  { key: "debit", label: "Debit" },
  { key: "credit", label: "Credit" },
  { key: "closingDebit", label: "Closing Dr" },
  { key: "closingCredit", label: "Closing Cr" },
];

function tbTotals(rows: Gstr1TrialBalanceRow[]): TbTotals {
  const t: TbTotals = { openingDebit: 0, openingCredit: 0, debit: 0, credit: 0, closingDebit: 0, closingCredit: 0 };
  for (const r of rows) for (const { key } of TB_AMOUNTS) t[key] += r[key];
  return t;
}

function tbAmount(v: number): string {
  return Math.abs(v) < 0.005 ? "" : fmtMoney(v);
}

const TB_PAGE = 400;

function TrialBalanceView({ rows, ledgerRecon }: { rows: Gstr1TrialBalanceRow[]; ledgerRecon: Gstr1LedgerReconRow[] }) {
  const [search, setSearch] = useState("");
  const [group, setGroup] = useState("");
  const [limit, setLimit] = useState(TB_PAGE);
  const hsnVsTb = useMemo(
    () =>
      ledgerRecon
        .filter((r) => r.trialBalance !== 0 || r.hsnTaxable !== 0)
        .sort((a, b) => a.salesLedger.localeCompare(b.salesLedger)),
    [ledgerRecon],
  );
  const totTbIncome = useMemo(() => hsnVsTb.reduce((s, r) => s + r.trialBalance, 0), [hsnVsTb]);
  const totHsnTax = useMemo(() => hsnVsTb.reduce((s, r) => s + r.hsnTaxable, 0), [hsnVsTb]);
  const totTbDiff = totTbIncome - totHsnTax;
  const groupKey = (r: Gstr1TrialBalanceRow) => `${r.primary} › ${r.group}`;
  const groupOptions = useMemo(() => [...new Set(rows.map(groupKey))], [rows]);
  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    return rows.filter(
      (r) =>
        (!group || groupKey(r) === group) &&
        (!q || `${r.ledger} ${r.under} ${r.group} ${r.company}`.toLowerCase().includes(q)),
    );
  }, [rows, search, group]);
  const groups = useMemo(() => {
    const map = new Map<string, Gstr1TrialBalanceRow[]>();
    for (const r of filtered) {
      const k = groupKey(r);
      const list = map.get(k);
      if (list) list.push(r);
      else map.set(k, [r]);
    }
    return [...map.entries()];
  }, [filtered]);
  const all = useMemo(() => tbTotals(rows), [rows]);
  const shown = useMemo(() => tbTotals(filtered), [filtered]);
  const balanced = (a: number, b: number) => Math.abs(a - b) < 1;
  const ok =
    balanced(all.openingDebit, all.openingCredit) &&
    balanced(all.debit, all.credit) &&
    balanced(all.closingDebit, all.closingCredit);
  const adjustments = rows.filter((r) => r.isAdjustment);
  const multiCompany = new Set(rows.map((r) => r.company)).size > 1;

  if (rows.length === 0) {
    return (
      <div className="flex flex-col items-center px-5 py-10 text-center">
        <Inbox className="mb-2 h-6 w-6 text-primary" />
        <p className="text-sm text-muted-foreground">No ledger balances for this period.</p>
      </div>
    );
  }

  let budget = limit;
  const th = "whitespace-nowrap border border-border bg-muted px-2 py-1.5 text-left font-semibold";
  const td = "whitespace-nowrap border border-border px-2 py-1";
  const num = cn(td, "text-right tabular-nums");
  return (
    <>
      {hsnVsTb.length > 0 ? (
        <div className="space-y-3 border-b border-border p-4">
          <p className="text-sm font-semibold">HSN Summary vs Trial Balance (Sales / Income Ledgers)</p>
          <div className="max-h-[45vh] overflow-auto rounded-md border border-border">
            <table className="w-full border-collapse text-xs">
              <thead className="sticky top-0 z-10">
                <tr>
                  <th className={th}>Particular</th>
                  <th className={cn(th, "text-right")}>Trial Balance (Net Credit)</th>
                  <th className={cn(th, "text-right")}>HSN Taxable Value</th>
                  <th className={cn(th, "text-right")}>Diff (TB − HSN)</th>
                </tr>
              </thead>
              <tbody>
                {hsnVsTb.map((r) => {
                  const diff = r.trialBalance - r.hsnTaxable;
                  return (
                    <tr key={r.salesLedger} className={cn(Math.abs(diff) > 1 && "bg-amber-50/70 dark:bg-amber-950/20")}>
                      <td className={td}>{r.salesLedger}</td>
                      <td className={num}>{money.format(r.trialBalance)}</td>
                      <td className={num}>{money.format(r.hsnTaxable)}</td>
                      <td className={num}>{reconDiff(diff)}</td>
                    </tr>
                  );
                })}
                <tr className="bg-primary/5 font-semibold">
                  <td className={td}>NET INCOME AS PER TRIAL BALANCE / AS PER HSN SUMMARY</td>
                  <td className={num}>{money.format(totTbIncome)}</td>
                  <td className={num}>{money.format(totHsnTax)}</td>
                  <td className={num}>{reconDiff(totTbDiff)}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      ) : null}
      <div className="flex flex-col gap-2 border-b border-border px-4 py-3 sm:flex-row sm:items-center">
        <Input
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setLimit(TB_PAGE);
          }}
          placeholder="Search ledger, group or company"
          className="h-9 sm:max-w-xs"
        />
        <select
          value={group}
          onChange={(e) => {
            setGroup(e.target.value);
            setLimit(TB_PAGE);
          }}
          className={cn(SELECT_CLASS, "sm:max-w-xs")}
        >
          <option value="">All groups ({count.format(groupOptions.length)})</option>
          {groupOptions.map((g) => (
            <option key={g} value={g}>
              {g}
            </option>
          ))}
        </select>
        <span
          className={cn(
            "inline-flex items-center gap-1 text-xs sm:ml-auto",
            ok ? "text-emerald-700" : "font-semibold text-red-700",
          )}
        >
          {ok ? <CheckCircle2 className="h-3.5 w-3.5" /> : <AlertTriangle className="h-3.5 w-3.5" />}
          {ok ? "Dr = Cr" : "Totals do not balance"}
          {adjustments.length > 0 ? " · includes adjustment rows" : ""}
        </span>
      </div>

      <div className="hidden overflow-x-auto md:block">
        <table className="w-full border-collapse text-sm">
          <thead>
            <tr className="bg-primary/10 text-left text-xs text-primary">
              <th className="px-3 py-2 font-semibold">Ledger</th>
              <th className="px-3 py-2 font-semibold">Sub-group</th>
              {multiCompany ? <th className="px-3 py-2 font-semibold">Company</th> : null}
              {TB_AMOUNTS.map((a) => (
                <th key={a.key} className="whitespace-nowrap px-3 py-2 text-right font-semibold">
                  {a.label}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {groups.map(([key, list]) => {
              if (budget <= 0) return null;
              const visible = list.slice(0, budget);
              budget -= visible.length;
              const t = tbTotals(list);
              return (
                <Fragment key={key}>
                  <tr className="bg-primary/5">
                    <td colSpan={multiCompany ? 9 : 8} className="px-3 py-1.5 text-xs font-semibold text-primary">
                      {key}
                    </td>
                  </tr>
                  {visible.map((r) => (
                    <tr
                      key={`${r.company}|${r.ledger}`}
                      className={cn("border-b border-border/60", r.isAdjustment && "bg-amber-50/70")}
                    >
                      <td className="px-3 py-1">{r.ledger}</td>
                      <td className="px-3 py-1 text-xs text-muted-foreground">{r.under}</td>
                      {multiCompany ? <td className="px-3 py-1 text-xs text-muted-foreground">{r.company}</td> : null}
                      {TB_AMOUNTS.map((a) => (
                        <td key={a.key} className="whitespace-nowrap px-3 py-1 text-right tabular-nums">
                          {tbAmount(r[a.key])}
                        </td>
                      ))}
                    </tr>
                  ))}
                  <tr className="border-b border-border text-xs font-semibold italic">
                    <td className="px-3 py-1" colSpan={multiCompany ? 3 : 2}>
                      Total {key.split(" › ")[1]}
                    </td>
                    {TB_AMOUNTS.map((a) => (
                      <td key={a.key} className="whitespace-nowrap px-3 py-1 text-right tabular-nums">
                        {tbAmount(t[a.key])}
                      </td>
                    ))}
                  </tr>
                </Fragment>
              );
            })}
            <tr className="bg-primary/10 font-semibold">
              <td className="px-3 py-2" colSpan={multiCompany ? 3 : 2}>
                {filtered.length === rows.length ? "Grand Total" : `Total of ${count.format(filtered.length)} shown`}
              </td>
              {TB_AMOUNTS.map((a) => (
                <td key={a.key} className="whitespace-nowrap px-3 py-2 text-right tabular-nums">
                  {fmtMoney(shown[a.key])}
                </td>
              ))}
            </tr>
          </tbody>
        </table>
      </div>

      <div className="divide-y divide-border md:hidden">
        <div className="bg-primary/5 px-4 py-3">
          <p className="text-xs font-semibold text-primary">
            {filtered.length === rows.length ? "Grand Total" : `Total of ${count.format(filtered.length)} shown`}
          </p>
          <div className="mt-1.5 grid grid-cols-2 gap-x-3 gap-y-1 text-xs">
            {TB_AMOUNTS.map((a) => (
              <div key={a.key} className="flex justify-between gap-2">
                <span className="text-muted-foreground">{a.label}</span>
                <span className="font-semibold tabular-nums">{fmtMoney(shown[a.key])}</span>
              </div>
            ))}
          </div>
        </div>
        {groups.map(([key, list]) => {
          const t = tbTotals(list);
          return (
            <div key={key} className="px-4 py-3">
              <p className="text-xs font-semibold text-primary">{key}</p>
              <p className="text-[11px] text-muted-foreground">
                {count.format(list.length)} ledgers · Closing Dr {fmtMoney(t.closingDebit)} · Cr {fmtMoney(t.closingCredit)}
              </p>
              <div className="mt-2 space-y-2">
                {list.slice(0, 50).map((r) => (
                  <div
                    key={`${r.company}|${r.ledger}`}
                    className={cn("rounded border border-border/70 p-2 text-xs", r.isAdjustment && "bg-amber-50/70")}
                  >
                    <p className="break-words font-medium">{r.ledger}</p>
                    <div className="mt-1 grid grid-cols-2 gap-x-3 gap-y-0.5">
                      {TB_AMOUNTS.filter((a) => Math.abs(r[a.key]) >= 0.005).map((a) => (
                        <div key={a.key} className="flex justify-between gap-2">
                          <span className="text-muted-foreground">{a.label}</span>
                          <span className="tabular-nums">{fmtMoney(r[a.key])}</span>
                        </div>
                      ))}
                    </div>
                  </div>
                ))}
                {list.length > 50 ? (
                  <p className="text-[11px] text-muted-foreground">
                    +{count.format(list.length - 50)} more — search or use Excel for the full list
                  </p>
                ) : null}
              </div>
            </div>
          );
        })}
      </div>

      {filtered.length > limit ? (
        <div className="hidden items-center justify-between gap-2 border-t border-border px-4 py-2.5 text-xs text-muted-foreground md:flex">
          <span>
            Showing {count.format(limit)} of {count.format(filtered.length)} ledgers (totals cover all; Excel has everything)
          </span>
          <Button type="button" variant="outline" size="sm" className="h-8" onClick={() => setLimit((n) => n + TB_PAGE * 3)}>
            Show more
          </Button>
        </div>
      ) : null}
      {adjustments.length > 0 ? (
        <p className="border-t border-border px-4 py-2 text-xs text-muted-foreground">
          Highlighted rows are not ERP ledgers: previous years&apos; P&amp;L carried forward (P&amp;L groups restart on 1
          April) and the difference in ERP postings, shown so that Dr = Cr.
        </p>
      ) : null}
    </>
  );
}

function PivotTable({
  title,
  rows,
  h1,
  h2,
  v1,
  v2,
}: {
  title: string;
  rows: Gstr1LedgerReconRow[];
  h1: string;
  h2: string;
  v1: (r: Gstr1LedgerReconRow) => number;
  v2: (r: Gstr1LedgerReconRow) => number;
}) {
  return (
    <div className="min-w-0">
      <p className="mb-1 text-sm font-semibold">{title}</p>
      <div className="overflow-x-auto rounded border border-border">
        <table className="w-full border-collapse text-xs sm:text-sm">
          <thead>
            <tr className="border-b border-border bg-sky-100 text-left font-semibold text-slate-800">
              <th className="px-2 py-1.5">Row Labels</th>
              <th className="whitespace-nowrap px-2 py-1.5 text-right">{h1}</th>
              <th className="whitespace-nowrap px-2 py-1.5 text-right">{h2}</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((r) => (
              <tr
                key={r.salesLedger}
                className={cn("border-b border-border/50", hasPivotDiff(r) && "bg-yellow-100/80")}
              >
                <td className="px-2 py-1">{r.salesLedger}</td>
                <td className="whitespace-nowrap px-2 py-1 text-right tabular-nums">{fmtMoney(v1(r))}</td>
                <td className="whitespace-nowrap px-2 py-1 text-right tabular-nums">{fmtMoney(v2(r))}</td>
              </tr>
            ))}
            <tr className="border-t-2 border-slate-400 bg-sky-100 font-semibold">
              <td className="px-2 py-1.5">Grand Total</td>
              <td className="whitespace-nowrap px-2 py-1.5 text-right tabular-nums">
                {fmtMoney(rows.reduce((s, r) => s + v1(r), 0))}
              </td>
              <td className="whitespace-nowrap px-2 py-1.5 text-right tabular-nums">
                {fmtMoney(rows.reduce((s, r) => s + v2(r), 0))}
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  );
}

function hasPivotDiff(r: Gstr1LedgerReconRow): boolean {
  return Math.abs(r.registerGross - r.hsnInvoiceValue) > 1 || Math.abs(r.registerValue - r.hsnTaxable) > 1;
}

function reconDiff(v: number): ReactNode {
  return <span className={cn(Math.abs(v) > 1 && "font-semibold text-amber-700")}>{fmtMoney(v)}</span>;
}

const reconDiffColumns: Column<Gstr1LedgerReconRow>[] = [
  { header: "Sales ledger", role: "title", className: "min-w-[14rem]", cell: (r) => r.salesLedger },
  {
    header: "Diff in invoice value",
    value: (r) => r.diffInvoiceValue,
    cell: (r) => reconDiff(r.diffInvoiceValue),
    sum: true,
  },
  {
    header: "Invoice value — causes",
    className: "min-w-[20rem] text-xs text-muted-foreground",
    cell: (r) => r.invoiceRemarks || "—",
  },
  {
    header: "Diff in taxable value",
    value: (r) => r.diffRegisterHsn,
    cell: (r) => reconDiff(r.diffRegisterHsn),
    sum: true,
  },
  { header: "Trial balance", value: (r) => r.trialBalance },
  { header: "Reg value − TB", value: (r) => r.diffRegisterTb, cell: (r) => reconDiff(r.diffRegisterTb), sum: true },
  {
    header: "Taxable / TB remarks",
    role: "subtitle",
    className: "min-w-[18rem] text-xs text-muted-foreground",
    cell: (r) => r.remarks || "—",
  },
];

function LedgerReconView({ report }: { report: Gstr1Report }) {
  const rows = report.ledgerRecon ?? [];
  const pivotRows = rows.filter(
    (r) => r.registerGross !== 0 || r.registerValue !== 0 || r.hsnInvoiceValue !== 0 || r.hsnTaxable !== 0,
  );
  if (pivotRows.length === 0) {
    return (
      <div className="flex flex-col items-center px-5 py-10 text-center">
        <Inbox className="mb-2 h-6 w-6 text-primary" />
        <p className="text-sm text-muted-foreground">No sales in this period.</p>
      </div>
    );
  }

  const totRegGross = pivotRows.reduce((s, r) => s + r.registerGross, 0);
  const totRegVal = pivotRows.reduce((s, r) => s + r.registerValue, 0);
  const totHsnInv = pivotRows.reduce((s, r) => s + r.hsnInvoiceValue, 0);
  const totHsnTax = pivotRows.reduce((s, r) => s + r.hsnTaxable, 0);
  const totDiffGross = totRegGross - totHsnInv;
  const totDiffTax = totRegVal - totHsnTax;

  // Reconciliation bridge: CDNR / CDNUR notes + Export WPAY IGST
  const noteMap = new Map<string, { no: string; gross: number; taxable: number }>();
  for (const n of [...report.cdnr, ...report.cdnur]) {
    const key = `${n.company}|${n.erpNoteNo}`;
    const sign = n.noteType === "C" ? -1 : 1;
    const prev = noteMap.get(key);
    if (prev) {
      prev.taxable += sign * n.taxable;
    } else {
      noteMap.set(key, { no: n.noteNo, gross: sign * n.noteValue, taxable: sign * n.taxable });
    }
  }
  const notes = [...noteMap.values()];
  const expIgst = report.exp
    .filter((x) => x.exportType.toUpperCase() === "WPAY")
    .reduce((s, x) => s + x.igst, 0);
  const adjGross = notes.reduce((s, n) => s + n.gross, 0) + expIgst;
  const adjTax = notes.reduce((s, n) => s + n.taxable, 0);
  const netGross = adjGross + totDiffGross;
  const netTax = adjTax + totDiffTax;

  const th = "whitespace-nowrap border border-border bg-muted px-2 py-1.5 text-left font-semibold";
  const td = "whitespace-nowrap border border-border px-2 py-1";
  const num = cn(td, "text-right tabular-nums");

  return (
    <div className="space-y-4 p-3">
      <div className="max-h-[65vh] overflow-auto rounded-md border border-border">
        <table className="min-w-max border-collapse text-xs">
          <thead className="sticky top-0 z-10">
            <tr>
              <th colSpan={3} className={cn(th, "bg-sky-50 dark:bg-sky-950/40")}>
                Sales Reg.
              </th>
              <th colSpan={2} className={cn(th, "bg-amber-50 dark:bg-amber-950/40 text-center")}>
                Difference (Sales Reg. − HSN)
              </th>
              <th colSpan={3} className={cn(th, "bg-sky-50 dark:bg-sky-950/40")}>
                HSN Reg.
              </th>
            </tr>
            <tr>
              <th className={th}>Row Labels</th>
              <th className={cn(th, "text-right")}>Sum of GrossAmount</th>
              <th className={cn(th, "text-right")}>Sum of Value</th>
              <th className={cn(th, "text-right")}>Diff (Gross)</th>
              <th className={cn(th, "text-right")}>Diff (Taxable)</th>
              <th className={th}>Row Labels</th>
              <th className={cn(th, "text-right")}>Sum of Invoice Value</th>
              <th className={cn(th, "text-right")}>Sum of Taxable Value</th>
            </tr>
          </thead>
          <tbody>
            {pivotRows.map((r) => {
              const hasReg = r.registerGross !== 0 || r.registerValue !== 0;
              const hasHsn = r.hsnInvoiceValue !== 0 || r.hsnTaxable !== 0;
              const diffGross = r.registerGross - r.hsnInvoiceValue;
              const diffTax = r.registerValue - r.hsnTaxable;
              return (
                <tr key={r.salesLedger} className={cn(hasPivotDiff(r) && "bg-amber-50/70 dark:bg-amber-950/20")}>
                  <td className={td}>{hasReg ? r.salesLedger : ""}</td>
                  <td className={num}>{hasReg ? money.format(r.registerGross) : ""}</td>
                  <td className={num}>{hasReg ? money.format(r.registerValue) : ""}</td>
                  <td className={num}>{reconDiff(diffGross)}</td>
                  <td className={num}>{reconDiff(diffTax)}</td>
                  <td className={td}>{hasHsn ? r.salesLedger : ""}</td>
                  <td className={num}>{hasHsn ? money.format(r.hsnInvoiceValue) : ""}</td>
                  <td className={num}>{hasHsn ? money.format(r.hsnTaxable) : ""}</td>
                </tr>
              );
            })}
            <tr className="bg-primary/5 font-semibold">
              <td className={td}>Grand Total</td>
              <td className={num}>{money.format(totRegGross)}</td>
              <td className={num}>{money.format(totRegVal)}</td>
              <td className={num}>{reconDiff(totDiffGross)}</td>
              <td className={num}>{reconDiff(totDiffTax)}</td>
              <td className={td}>Grand Total</td>
              <td className={num}>{money.format(totHsnInv)}</td>
              <td className={num}>{money.format(totHsnTax)}</td>
            </tr>
          </tbody>
        </table>
      </div>

      {(notes.length > 0 || expIgst !== 0) ? (
        <div className="max-w-3xl overflow-auto rounded-md border border-border">
          <table className="w-full border-collapse text-xs">
            <thead>
              <tr>
                <th className={th}>Reconciliation Bridge</th>
                <th className={cn(th, "text-right")}>Gross / Invoice Value</th>
                <th className={cn(th, "text-right")}>Taxable Value</th>
              </tr>
            </thead>
            <tbody>
              {notes.length > 0 ? (
                <>
                  <tr className="bg-muted/40 font-semibold">
                    <td className={td} colSpan={3}>
                      Add: CDNR / CDNUR ({notes.length})
                    </td>
                  </tr>
                  {notes.map((n) => (
                    <tr key={n.no}>
                      <td className={cn(td, "pl-6 font-mono")}>{n.no}</td>
                      <td className={num}>{money.format(n.gross)}</td>
                      <td className={num}>{money.format(n.taxable)}</td>
                    </tr>
                  ))}
                </>
              ) : null}
              {expIgst !== 0 ? (
                <tr>
                  <td className={cn(td, "font-medium")}>Add: IGST Refund Receivable Under Rebate (EXP WPAY)</td>
                  <td className={num}>{money.format(expIgst)}</td>
                  <td className={num} />
                </tr>
              ) : null}
              <tr className="bg-primary/5 font-semibold">
                <td className={td}>Total Adjustments</td>
                <td className={num}>{money.format(adjGross)}</td>
                <td className={num}>{money.format(adjTax)}</td>
              </tr>
              <tr className="bg-muted/60 font-semibold">
                <td className={td}>Net Difference after Adjustments (Total Adj + Grand Total Diff)</td>
                <td className={num}>{reconDiff(netGross)}</td>
                <td className={num}>{reconDiff(netTax)}</td>
              </tr>
            </tbody>
          </table>
        </div>
      ) : null}
    </div>
  );
}

// ---------------------------------------------------------------- DOC

function monthLabel(iso: string | Date) {
  return new Date(iso).toLocaleDateString("en-IN", { month: "short", year: "2-digit" }).replace(" ", "-");
}

function DocBlock({ month, rows }: { month: string; rows: GstDocumentSeries[] }) {
  const total = rows.reduce((s, r) => s + r.totalNumber, 0);
  const cancelled = rows.reduce((s, r) => s + r.cancelled, 0);
  const td = "whitespace-nowrap border border-border px-2 py-1";
  const num = cn(td, "text-right tabular-nums");
  return (
    <div className="w-fit rounded-md border border-border">
      <table className="min-w-max border-collapse text-xs [&_th]:whitespace-nowrap">
        <thead>
          <tr>
            <th colSpan={3} className="border border-border px-2 py-1.5 text-left font-semibold underline">
              {month}
            </th>
            <th className="border border-border px-2 py-1.5 text-right text-muted-foreground">Net issued</th>
            <th className="border border-border px-2 py-1.5 text-right font-semibold">{count.format(total - cancelled)}</th>
          </tr>
          <tr className="bg-[#0070C0] text-white">
            <th colSpan={3} className="border border-border" />
            <th className="border border-border px-2 py-1 text-right font-semibold">Total Number</th>
            <th className="border border-border px-2 py-1 text-right font-semibold">Total Cancelled</th>
          </tr>
          <tr>
            <th colSpan={3} className="border border-border" />
            <th className="border border-border px-2 py-1 text-right font-semibold tabular-nums">{count.format(total)}</th>
            <th className="border border-border px-2 py-1 text-right font-semibold tabular-nums">{count.format(cancelled)}</th>
          </tr>
          <tr className="bg-[#F8CBAD] text-black">
            {["Nature of Document", "Sr. No. From", "Sr. No. To", "Total Number", "Cancelled"].map((h, i) => (
              <th key={h} className={cn("border border-border px-2 py-1.5 font-semibold", i >= 3 ? "text-right" : "text-left")}>
                {h}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.length === 0 ? (
            <tr>
              <td colSpan={5} className={cn(td, "text-center text-muted-foreground")}>
                No documents
              </td>
            </tr>
          ) : (
            rows.map((r) => (
              <tr key={`${r.nature}|${r.series}`}>
                <td className={td}>{r.nature}</td>
                <td className={cn(td, "font-mono")}>{r.fromNo}</td>
                <td className={cn(td, "font-mono")}>{r.toNo}</td>
                <td className={num}>{count.format(r.totalNumber)}</td>
                <td className={cn(num, r.cancelled > 0 && "font-semibold text-red-600")}>{count.format(r.cancelled)}</td>
              </tr>
            ))
          )}
        </tbody>
      </table>
    </div>
  );
}

function DocView({ report }: { report: Gstr1Report }) {
  const [onlyCancelled, setOnlyCancelled] = useState(false);
  const [limit, setLimit] = useState(PAGE_SIZE);
  const prev = report.prevDocs ?? [];
  const curMonth = monthLabel(report.from);
  const prevMonth = report.prevDocsFrom ? monthLabel(report.prevDocsFrom) : "Previous month";
  const hasDocs = report.docs.length > 0 || prev.length > 0;

  const numbers = useMemo(() => {
    const out: { docNo: string; series: string; serial: number; expected: number; cancelled: boolean; company: string }[] = [];
    const sorted = report.docs.filter((d) => !d.nature.startsWith("Invoices for inward supply")).sort(
      (a, b) => a.company.localeCompare(b.company) || a.fromNo.localeCompare(b.fromNo),
    );
    for (const s of sorted) {
      const list = s.numbers ?? [];
      list.forEach((n, i) =>
        out.push({
          docNo: n.docNo,
          series: s.series,
          serial: n.serial,
          expected: list[0].serial + i,
          cancelled: n.cancelled,
          company: s.company,
        }),
      );
    }
    return out;
  }, [report.docs]);
  const shown = onlyCancelled ? numbers.filter((n) => n.cancelled || n.serial !== n.expected) : numbers;
  const cancelledCount = numbers.filter((n) => n.cancelled).length;
  const breaks = numbers.filter((n) => n.serial !== n.expected).length;

  if (!hasDocs) {
    return (
      <div className="flex flex-col items-center px-5 py-10 text-center">
        <Inbox className="mb-2 h-6 w-6 text-primary" />
        <p className="text-sm text-muted-foreground">No documents in this period.</p>
      </div>
    );
  }

  const th = "whitespace-nowrap border border-border bg-[#F8CBAD] px-2 py-1.5 text-left font-semibold text-black";
  const td = "whitespace-nowrap border border-border px-2 py-1";
  return (
    <div className="space-y-5 p-3">
      <div className="flex items-start gap-6 overflow-x-auto pb-1 [&>*]:shrink-0">
        <DocBlock month={curMonth} rows={report.docs} />
        <DocBlock month={prevMonth} rows={prev} />
      </div>

      <div className="space-y-2">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p className="text-sm font-semibold">
            Running number check ({count.format(numbers.length)} numbers ·{" "}
            <span className={cn(cancelledCount > 0 && "text-red-600")}>{count.format(cancelledCount)} cancelled</span>
            {breaks > 0 ? <span className="text-red-600"> · {count.format(breaks)} out of sequence</span> : null})
          </p>
          <Button
            type="button"
            variant={onlyCancelled ? "default" : "outline"}
            size="sm"
            className="h-8"
            onClick={() => {
              setOnlyCancelled((v) => !v);
              setLimit(PAGE_SIZE);
            }}
          >
            {onlyCancelled ? "Show all numbers" : "Only cancelled / breaks"}
          </Button>
        </div>
        <div className="max-h-[60vh] overflow-auto rounded-md border border-border">
          <table className="min-w-max border-collapse text-xs">
            <thead className="sticky top-0 z-10">
              <tr>
                {["InvNo", "InvNo", "X", "XX", "XXX", "XXXX", "TRUE/FALSE", "Cancel Invoice"].map((h, i) => (
                  <th key={`${h}${i}`} className={th}>
                    {h}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {shown.slice(0, limit).map((n) => {
                const ok = n.serial === n.expected;
                const parts = n.docNo.split("/");
                return (
                  <tr key={`${n.company}|${n.docNo}`} className={cn(n.cancelled && "bg-amber-50 dark:bg-amber-950/30")}>
                    <td className={cn(td, "font-mono")}>{n.docNo}</td>
                    {[0, 1, 2, 3].map((i) => (
                      <td
                        key={i}
                        className={cn(td, /^\d+$/.test(parts[i] ?? "") && Number(parts[i]) === n.serial && "text-right tabular-nums font-medium")}
                      >
                        {/^\d+$/.test(parts[i] ?? "") && Number(parts[i]) === n.serial ? n.serial : (parts[i] ?? "")}
                      </td>
                    ))}
                    <td className={cn(td, "text-right tabular-nums")}>{n.expected}</td>
                    <td className={cn(td, ok ? "text-emerald-700" : "bg-red-100 font-semibold text-red-700")}>
                      {ok ? "TRUE" : "FALSE"}
                    </td>
                    <td className={cn(td, "font-semibold text-red-600")}>{n.cancelled ? "Cancel" : ""}</td>
                  </tr>
                );
              })}
              {shown.length === 0 ? (
                <tr>
                  <td colSpan={8} className={cn(td, "text-center text-muted-foreground")}>
                    No cancelled numbers — every series runs without a gap.
                  </td>
                </tr>
              ) : null}
            </tbody>
          </table>
        </div>
        {shown.length > limit ? (
          <div className="flex items-center justify-between text-xs text-muted-foreground">
            <span>
              Showing {count.format(limit)} of {count.format(shown.length)}
            </span>
            <Button type="button" variant="outline" size="sm" className="h-8" onClick={() => setLimit((v) => v + PAGE_SIZE * 5)}>
              Show more
            </Button>
          </div>
        ) : null}
      </div>
    </div>
  );
}

// ---------------------------------------------------------------- tabs

type TabKey =
  | "summary"
  | "b2b"
  | "b2cl"
  | "b2cs"
  | "exp"
  | "cdnr"
  | "cdnur"
  | "nil"
  | "hsnB2b"
  | "hsnB2c"
  | "hsnSummary"
  | "salesRegister"
  | "branchTransfer"
  | "trialBalance"
  | "ledgerRecon"
  | "docs"
  | "exceptions";

const TABS: { key: TabKey; label: string; hint: string }[] = [
  { key: "summary", label: "GSTR-1", hint: "Section totals and reconciliation with ERP sales" },
  { key: "b2b", label: "B2B", hint: "Table 4 — invoices to registered persons, incl. SEZ and deemed exports" },
  { key: "cdnr", label: "CDNR", hint: "Table 9B — credit/debit notes to registered persons" },
  {
    key: "exp",
    label: "EXP",
    hint: "Table 6A — exports with/without payment of tax, checked against ICEGATE shipping bills (FOB, EGM, IGST paid)",
  },
  {
    key: "hsnSummary",
    label: "HSN Summary",
    hint: "Line-level HSN working as in the GSTR-1 working file — credit / debit note lines are editable",
  },
  { key: "hsnB2b", label: "HSN B2B", hint: "Table 12 — HSN summary of supplies to registered persons" },
  { key: "hsnB2c", label: "HSN B2C", hint: "Table 12 — HSN summary of supplies to unregistered persons" },
  { key: "salesRegister", label: "Sales Reg.", hint: "Invoice-line sales register for the period (branch transfers are in their own tab)" },
  {
    key: "branchTransfer",
    label: "Branch Transfer",
    hint: "Transfers between units of the same GSTIN — not reported in GSTR-1 and not included in the other sales tabs",
  },
  {
    key: "ledgerRecon",
    label: "Sales Reg vs HSN",
    hint: "Sales Register vs HSN Summary by sales ledger, with reconciliation bridge",
  },
  { key: "trialBalance", label: "TR Balance", hint: "Sales ledger postings for the period" },
  { key: "docs", label: "DOC", hint: "Table 13 — documents issued (from Document Summary)" },
  { key: "b2cl", label: "B2CL", hint: "Table 5 — inter-state invoices above ₹1,00,000 to unregistered persons" },
  { key: "b2cs", label: "B2CS", hint: "Table 7 — other supplies to unregistered persons, by place of supply and rate" },
  { key: "cdnur", label: "CDNUR", hint: "Table 9B — credit/debit notes to unregistered persons (B2CL / exports)" },
  { key: "nil", label: "Nil / Exempt", hint: "Table 8 — nil rated, exempted and non-GST supplies" },
  { key: "exceptions", label: "Exceptions", hint: "Items to review before filing" },
];

function tabCount(report: Gstr1Report, key: TabKey): number | null {
  switch (key) {
    case "b2b":
      return new Set(report.b2b.map((r) => `${r.company}|${r.invoiceNo}`)).size;
    case "b2cl":
      return new Set(report.b2cl.map((r) => `${r.company}|${r.invoiceNo}`)).size;
    case "b2cs":
      return report.b2cs.length;
    case "exp":
      return new Set(report.exp.map((r) => `${r.company}|${r.invoiceNo}`)).size;
    case "cdnr":
      return new Set(report.cdnr.map((r) => `${r.company}|${r.noteType}|${r.noteNo}`)).size;
    case "cdnur":
      return new Set(report.cdnur.map((r) => `${r.company}|${r.noteType}|${r.noteNo}`)).size;
    case "hsnB2b":
      return report.hsnB2b.length;
    case "hsnB2c":
      return report.hsnB2c.length;
    case "hsnSummary":
      return report.hsnLines?.length ?? 0;
    case "salesRegister":
      return new Set((report.salesRegister ?? []).map((r) => `${r.company}|${r.erpInvoiceNo}|${r.invoiceDate}`)).size;
    case "branchTransfer":
      return new Set((report.branchTransfers ?? []).map((r) => `${r.company}|${r.erpInvoiceNo}|${r.invoiceDate}`)).size;
    case "trialBalance":
      return report.trialBalance?.length ?? 0;
    case "ledgerRecon":
      return report.ledgerRecon?.length ?? 0;
    case "docs":
      return report.docs.length;
    case "exceptions":
      return report.exceptions.length;
    default:
      return null;
  }
}

const SEVERITY_STYLE: Record<Gstr1Exception["severity"], { icon: typeof Info; badge: string; row: string }> = {
  error: { icon: XCircle, badge: "bg-red-100 text-red-800", row: "border-l-red-500" },
  warning: { icon: AlertTriangle, badge: "bg-amber-100 text-amber-800", row: "border-l-amber-500" },
  info: { icon: Info, badge: "bg-sky-100 text-sky-800", row: "border-l-sky-400" },
};

function ExceptionsView({ exceptions }: { exceptions: Gstr1Exception[] }) {
  const [category, setCategory] = useState("");
  const [limit, setLimit] = useState(PAGE_SIZE);
  const categories = useMemo(() => {
    const map = new Map<string, { title: string; severity: Gstr1Exception["severity"]; n: number }>();
    for (const e of exceptions) {
      const cur = map.get(e.category);
      if (cur) cur.n++;
      else map.set(e.category, { title: e.title, severity: e.severity, n: 1 });
    }
    return Array.from(map.entries());
  }, [exceptions]);
  const rows = category ? exceptions.filter((e) => e.category === category) : exceptions;

  if (exceptions.length === 0) {
    return (
      <div className="flex flex-col items-center px-5 py-10 text-center">
        <CheckCircle2 className="mb-2 h-6 w-6 text-emerald-600" />
        <p className="text-sm text-muted-foreground">No exceptions — nothing needs review.</p>
      </div>
    );
  }

  return (
    <div>
      <div className="flex flex-wrap gap-1.5 border-b border-border p-3">
        <button
          type="button"
          onClick={() => setCategory("")}
          className={cn(
            "rounded-full border px-2.5 py-1 text-xs",
            category === "" ? "border-primary bg-primary text-primary-foreground" : "border-border bg-background",
          )}
        >
          All ({count.format(exceptions.length)})
        </button>
        {categories.map(([key, c]) => {
          const Icon = SEVERITY_STYLE[c.severity].icon;
          return (
            <button
              key={key}
              type="button"
              onClick={() => {
                setCategory(key);
                setLimit(PAGE_SIZE);
              }}
              className={cn(
                "inline-flex items-center gap-1 rounded-full border px-2.5 py-1 text-xs",
                category === key ? "border-primary bg-primary text-primary-foreground" : "border-border bg-background",
              )}
            >
              <Icon className="h-3.5 w-3.5" />
              {c.title} ({count.format(c.n)})
            </button>
          );
        })}
      </div>
      <ul className="divide-y divide-border">
        {rows.slice(0, limit).map((e, i) => {
          const s = SEVERITY_STYLE[e.severity];
          return (
            <li key={`${e.category}|${e.company}|${e.documentNo}|${i}`} className={cn("border-l-4 px-4 py-2.5", s.row)}>
              <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
                <span className={cn("rounded px-1.5 py-px text-[10px] font-semibold uppercase", s.badge)}>
                  {e.severity}
                </span>
                <span className="text-xs font-medium">{e.title}</span>
                {e.documentNo ? <span className="font-mono text-xs">{e.documentNo}</span> : null}
                {e.documentDate ? <span className="text-xs text-muted-foreground">{fmtDate(e.documentDate)}</span> : null}
                {e.amount ? <span className="ml-auto text-xs tabular-nums">₹ {fmtMoney(e.amount)}</span> : null}
              </div>
              <p className="mt-0.5 text-sm">{e.detail}</p>
              <p className="text-[11px] text-muted-foreground">
                {e.company}
                {e.party ? ` · ${e.party}` : ""}
              </p>
            </li>
          );
        })}
      </ul>
      {rows.length > limit ? (
        <div className="flex items-center justify-between gap-2 border-t border-border px-4 py-2.5 text-xs text-muted-foreground">
          <span>
            Showing {count.format(limit)} of {count.format(rows.length)}
          </span>
          <Button type="button" variant="outline" size="sm" className="h-8" onClick={() => setLimit((n) => n + PAGE_SIZE * 5)}>
            Show more
          </Button>
        </div>
      ) : null}
    </div>
  );
}

function SummaryView({ report }: { report: Gstr1Report }) {
  const balanced = Math.abs(report.reconciliationDifference) < 1;
  const sections = report.summary.filter((s) => s.section !== "DOCS");
  const docs = report.summary.find((s) => s.section === "DOCS");
  return (
    <div className="space-y-4 p-3 sm:p-4">
      <div className="overflow-x-auto rounded-xl border border-border">
        <table className="w-full border-collapse text-sm">
          <thead>
            <tr className="bg-primary/10 text-left text-xs text-primary">
              <th className="px-3 py-2 font-semibold">Section</th>
              <th className="px-3 py-2 text-right font-semibold">Docs</th>
              <th className="hidden px-3 py-2 text-right font-semibold sm:table-cell">Invoice value</th>
              <th className="px-3 py-2 text-right font-semibold">Taxable</th>
              <th className="px-3 py-2 text-right font-semibold">IGST</th>
              <th className="px-3 py-2 text-right font-semibold">CGST</th>
              <th className="px-3 py-2 text-right font-semibold">SGST</th>
            </tr>
          </thead>
          <tbody>
            {sections.map((s) => {
              const net = s.section === "NET";
              return (
                <tr
                  key={s.section}
                  className={cn("border-b border-border/70", net ? "bg-primary/5 font-semibold" : "bg-card")}
                >
                  <td className="px-3 py-1.5">
                    <span className="font-medium">{s.section}</span>
                    <span className="block text-[11px] font-normal text-muted-foreground">{s.label}</span>
                  </td>
                  <td className="px-3 py-1.5 text-right tabular-nums">{net ? "" : count.format(s.documents)}</td>
                  <td className="hidden px-3 py-1.5 text-right tabular-nums sm:table-cell">
                    {net ? "" : fmtMoney(s.invoiceValue)}
                  </td>
                  <td className="whitespace-nowrap px-3 py-1.5 text-right tabular-nums">{fmtMoney(s.taxable)}</td>
                  <td className="whitespace-nowrap px-3 py-1.5 text-right tabular-nums">{fmtMoney(s.igst)}</td>
                  <td className="whitespace-nowrap px-3 py-1.5 text-right tabular-nums">{fmtMoney(s.cgst)}</td>
                  <td className="whitespace-nowrap px-3 py-1.5 text-right tabular-nums">{fmtMoney(s.sgst)}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      {docs ? (
        <p className="text-xs text-muted-foreground">
          Documents issued (Table 13): {count.format(docs.documents)} net across {count.format(report.docs.length)}{" "}
          series. Credit notes are deducted in NET.
        </p>
      ) : null}

      <div className="rounded-xl border border-border">
        <div
          className={cn(
            "flex items-center gap-2 rounded-t-xl px-3 py-2 text-sm font-semibold",
            balanced ? "bg-emerald-50 text-emerald-800" : "bg-red-50 text-red-800",
          )}
        >
          <Scale className="h-4 w-4" />
          Reconciliation with ERP sales lines —{" "}
          {balanced ? "balanced" : `difference ₹ ${fmtMoney(report.reconciliationDifference)}`}
        </div>
        <div className="overflow-x-auto">
          <table className="w-full border-collapse text-sm">
            <thead>
              <tr className="bg-muted/40 text-left text-xs text-muted-foreground">
                <th className="px-3 py-2 font-semibold" />
                <th className="px-3 py-2 text-right font-semibold">Taxable</th>
                <th className="px-3 py-2 text-right font-semibold">IGST</th>
                <th className="px-3 py-2 text-right font-semibold">CGST</th>
                <th className="px-3 py-2 text-right font-semibold">SGST</th>
              </tr>
            </thead>
            <tbody>
              {report.reconciliation.map((r) => {
                const strong = r.label.startsWith("Expected") || r.label.startsWith("Reported") || r.label === "Difference";
                return (
                  <tr key={r.label} className={cn("border-t border-border/70", strong && "font-semibold")}>
                    <td className="min-w-[12rem] px-3 py-1.5">{r.label}</td>
                    <td className="whitespace-nowrap px-3 py-1.5 text-right tabular-nums">{fmtMoney(r.taxable)}</td>
                    <td className="whitespace-nowrap px-3 py-1.5 text-right tabular-nums">{fmtMoney(r.igst)}</td>
                    <td className="whitespace-nowrap px-3 py-1.5 text-right tabular-nums">{fmtMoney(r.cgst)}</td>
                    <td className="whitespace-nowrap px-3 py-1.5 text-right tabular-nums">{fmtMoney(r.sgst)}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        <p className="border-t border-border px-3 py-2 text-[11px] text-muted-foreground">
          Line values × exchange rate from the sales vouchers, compared with what the invoice sections report. Notes
          (CDNR/CDNUR) are reported separately and are not part of this check. Small paise differences come from
          per-invoice rounding.
        </p>
      </div>
    </div>
  );
}

// ---------------------------------------------------------------- page

function Kpi({
  icon: Icon,
  label,
  value,
  sub,
  tone = "default",
}: {
  icon: typeof Info;
  label: string;
  value: string;
  sub?: string;
  tone?: "default" | "warn" | "good" | "bad";
}) {
  return (
    <div className="rounded-2xl border border-border bg-card p-3.5 shadow-soft">
      <div className="flex items-center gap-2 text-xs text-muted-foreground">
        <Icon
          className={cn(
            "h-4 w-4",
            tone === "warn"
              ? "text-amber-600"
              : tone === "good"
                ? "text-emerald-600"
                : tone === "bad"
                  ? "text-red-600"
                  : "text-primary",
          )}
        />
        {label}
      </div>
      <p className="mt-1 truncate text-xl font-semibold tabular-nums md:text-2xl">{value}</p>
      {sub ? <p className="truncate text-[11px] text-muted-foreground">{sub}</p> : null}
    </div>
  );
}

export function Gstr1Return({ month, onMonthChange }: { month: string; onMonthChange: (month: string) => void }) {
  const [scope, setScope] = useState("");
  const [includeUnapproved, setIncludeUnapproved] = useState(true);
  const [tab, setTab] = useState<TabKey>("summary");
  const [refreshToken, setRefreshToken] = useState(0);
  const [exporting, setExporting] = useState(false);
  const bypassCacheRef = useRef(false);

  const { from, to } = monthRange(month);

  const query = useQuery({
    queryKey: ["gstr1-report", from, to, scope, includeUnapproved, refreshToken],
    queryFn: async () => {
      const refresh = bypassCacheRef.current;
      bypassCacheRef.current = false;
      return getGstr1Report(from, to, scope, includeUnapproved, refresh);
    },
    staleTime: 15 * 60_000,
    placeholderData: keepPreviousData,
    refetchOnWindowFocus: false,
  });

  const report = query.data;
  // The portal file is per GSTIN, so nothing is compared when the selection spans several.
  const gstin = report?.gstins.length === 1 && !query.isPlaceholderData ? report.gstins[0] : null;
  const einvoiceQuery = useQuery({
    queryKey: ["gstr1-einvoice", gstin, from, includeUnapproved, refreshToken],
    queryFn: () => getEInvoiceCompare(gstin ?? "", from, includeUnapproved),
    enabled: !!gstin,
    staleTime: 15 * 60_000,
    refetchOnWindowFocus: false,
  });
  const einvoices = gstin ? einvoiceQuery.data : undefined;
  const scopeOptions = useMemo(() => {
    const list = report?.scopes ?? [];
    return {
      all: list.find((s) => s.key === ""),
      groups: list.filter((s) => s.key.startsWith("gstin:")),
      units: list.filter((s) => s.key.startsWith("company:")),
    };
  }, [report?.scopes]);
  const knownScope = !report || report.scopes.some((s) => s.key === scope);

  const summary = (key: string) => report?.summary.find((s) => s.section === key);
  const net = summary("NET");
  const errors = report?.exceptions.filter((e) => e.severity === "error").length ?? 0;
  const warnings = report?.exceptions.filter((e) => e.severity === "warning").length ?? 0;
  const balanced = report ? Math.abs(report.reconciliationDifference) < 1 : true;

  async function exportExcel() {
    if (exporting) return;
    setExporting(true);
    try {
      await downloadGstr1Excel(from, to, scope, includeUnapproved);
      toast.success("GSTR-1 Excel downloaded");
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Download failed");
    } finally {
      setExporting(false);
    }
  }

  const activeTab = TABS.find((t) => t.key === tab) ?? TABS[0];

  return (
    <div className="space-y-5">
      <div className="rounded-2xl border border-border bg-card p-3 shadow-soft sm:p-3.5">
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-[10rem_minmax(0,1.6fr)_auto_auto] lg:items-end">
          <div className="space-y-1">
            <Label htmlFor="gstr1-month" className="text-xs text-muted-foreground">
              Return period
            </Label>
            <Input
              id="gstr1-month"
              type="month"
              value={month}
              onChange={(e) => e.target.value && onMonthChange(e.target.value)}
              className="h-9 bg-background"
            />
          </div>
          <div className="min-w-0 space-y-1">
            <Label htmlFor="gstr1-scope" className="text-xs text-muted-foreground">
              Company / GSTIN
            </Label>
            <select
              id="gstr1-scope"
              value={scope}
              onChange={(e) => setScope(e.target.value)}
              className={SELECT_CLASS}
            >
              {!knownScope ? <option value={scope}>{scope.replace(/^company:|^gstin:/, "")}</option> : null}
              <option value="">{scopeOptions.all?.label ?? "All companies"} (review only — multiple GSTINs)</option>
              {scopeOptions.groups.length > 0 ? (
                <optgroup label="GSTIN — all units filing together">
                  {scopeOptions.groups.map((s) => (
                    <option key={s.key} value={s.key}>
                      {s.label} · {s.gstin}
                    </option>
                  ))}
                </optgroup>
              ) : null}
              <optgroup label="Single unit">
                {scopeOptions.units.map((s) => (
                  <option key={s.key} value={s.key}>
                    {s.label}
                    {s.gstin ? ` · ${s.gstin}` : ""}
                  </option>
                ))}
              </optgroup>
            </select>
          </div>
          <label className="flex h-9 cursor-pointer items-center gap-2 rounded-md border border-border bg-background px-3 text-sm">
            <input
              type="checkbox"
              checked={includeUnapproved}
              onChange={(e) => setIncludeUnapproved(e.target.checked)}
              className="h-4 w-4 accent-primary"
            />
            Include unapproved vouchers
          </label>
          <div className="flex flex-wrap items-end gap-2">
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="h-9 gap-1.5"
              disabled={query.isFetching}
              onClick={() => {
                bypassCacheRef.current = true;
                setRefreshToken((n) => n + 1);
              }}
            >
              <RefreshCw className={cn("h-4 w-4", query.isFetching && "animate-spin")} />
              Refresh
            </Button>
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="h-9 gap-1.5"
              disabled={!report || exporting || query.isFetching}
              onClick={() => void exportExcel()}
            >
              {exporting ? <Loader2 className="h-4 w-4 animate-spin" /> : <Download className="h-4 w-4" />}
              Excel
            </Button>
            <EInvoiceFetchButton gstin={gstin} month={month} />
          </div>
        </div>
        {report ? (
          <p className="mt-2.5 text-xs text-muted-foreground">
            {report.scopeLabel}
            {report.gstins.length === 1 ? ` · GSTIN ${report.gstins[0]}` : ""} · {formatMonth(month)} ·{" "}
            {report.companies.length} unit{report.companies.length === 1 ? "" : "s"}
          </p>
        ) : null}
      </div>

      {report && report.gstins.length > 1 ? (
        <div className="flex items-start gap-3 rounded-2xl border border-amber-300 bg-amber-50 p-3.5 text-sm text-amber-900">
          <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
          <p>
            This selection spans {report.gstins.length} GSTINs. A GSTR-1 is filed per GSTIN — use it for review only
            and pick a GSTIN or unit before downloading the Excel for filing.
          </p>
        </div>
      ) : null}

      {query.isError ? (
        <div
          role="alert"
          className="flex items-start gap-3 rounded-2xl border border-destructive/30 bg-destructive/5 p-4 text-sm"
        >
          <AlertCircle className="mt-0.5 h-4 w-4 shrink-0 text-destructive" />
          <div>
            <p className="font-semibold text-destructive">Could not load GSTR-1</p>
            <p className="text-muted-foreground">
              {query.error instanceof Error ? query.error.message : "Failed to load GSTR-1 report."}
            </p>
          </div>
        </div>
      ) : null}

      {query.isFetching && !report ? (
        <div className="flex items-center gap-2 rounded-2xl border border-border bg-card p-6 text-sm text-muted-foreground shadow-soft">
          <Loader2 className="h-4 w-4 animate-spin text-primary" />
          Building GSTR-1 for {formatMonth(month)}…
        </div>
      ) : null}

      {report ? (
        <>
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <Kpi icon={Landmark} label="Net taxable value" value={`₹ ${fmtMoney(net?.taxable)}`} />
            <Kpi
              icon={FileText}
              label="Net tax"
              value={`₹ ${fmtMoney((net?.igst ?? 0) + (net?.cgst ?? 0) + (net?.sgst ?? 0))}`}
              sub={`IGST ${fmtMoney(net?.igst)} · CGST ${fmtMoney(net?.cgst)} · SGST ${fmtMoney(net?.sgst)}`}
            />
            <Kpi
              icon={Scale}
              label="Reconciliation"
              value={balanced ? "Balanced" : `₹ ${fmtMoney(report.reconciliationDifference)}`}
              sub="vs ERP sales voucher lines"
              tone={balanced ? "good" : "bad"}
            />
            <Kpi
              icon={AlertTriangle}
              label="Exceptions"
              value={count.format(report.exceptions.length)}
              sub={`${errors} error${errors === 1 ? "" : "s"} · ${warnings} warning${warnings === 1 ? "" : "s"}`}
              tone={errors > 0 ? "bad" : warnings > 0 ? "warn" : "good"}
            />
          </div>

          <section className="overflow-hidden rounded-2xl border border-border bg-card shadow-soft">
            <div className="overflow-x-auto border-b border-border bg-muted/30">
              <div className="flex min-w-max gap-1 p-1.5" role="tablist">
                {TABS.map((t) => {
                  const n = tabCount(report, t.key);
                  const active = t.key === tab;
                  return (
                    <button
                      key={t.key}
                      type="button"
                      role="tab"
                      aria-selected={active}
                      onClick={() => setTab(t.key)}
                      className={cn(
                        "inline-flex items-center gap-1.5 whitespace-nowrap rounded-lg px-3 py-1.5 text-sm transition-colors",
                        active ? "bg-primary text-primary-foreground shadow-sm" : "text-muted-foreground hover:bg-background",
                      )}
                    >
                      {t.label}
                      {n !== null ? (
                        <span
                          className={cn(
                            "rounded-full px-1.5 text-[11px] tabular-nums",
                            active
                              ? "bg-primary-foreground/20"
                              : t.key === "exceptions" && n > 0
                                ? "bg-amber-100 text-amber-800"
                                : "bg-muted",
                          )}
                        >
                          {count.format(n)}
                        </span>
                      ) : null}
                    </button>
                  );
                })}
              </div>
            </div>
            <p className="border-b border-border px-4 py-2 text-xs text-muted-foreground">{activeTab.hint}</p>
            {tab === "b2b" || tab === "cdnr" || tab === "cdnur" || tab === "exp" ? (
              einvoiceQuery.isError ? (
                <p className="border-b border-border px-4 py-2 text-xs text-destructive">
                  E-invoice check failed:{" "}
                  {einvoiceQuery.error instanceof Error ? einvoiceQuery.error.message : "unknown error"}
                </p>
              ) : (
                <EInvoiceSummary data={einvoices} section={tab} />
              )
            ) : null}
            {tab === "b2cl" || tab === "b2cs" ? (
              <p className="border-b border-border px-4 py-2 text-xs text-muted-foreground">
                E-invoice check: not applicable, because B2C sales do not get e-invoices.
              </p>
            ) : null}

            <div className={cn(query.isFetching && "opacity-60 transition-opacity")}>
              {tab === "summary" ? <SummaryView report={report} /> : null}
              {tab === "b2b" ? <B2bWorkingTable key={`b2b|${scope}|${from}`} rows={report.b2b} einvoices={einvoices} /> : null}
              {tab === "b2cl" ? (
                <DataTable
                  key={`b2cl|${scope}|${from}`}
                  rows={report.b2cl}
                  columns={b2clColumns}
                  rowKey={(r, i) => `${r.company}|${r.invoiceNo}|${r.rate}|${i}`}
                />
              ) : null}
              {tab === "b2cs" ? (
                <DataTable
                  key={`b2cs|${scope}|${from}`}
                  rows={report.b2cs}
                  columns={b2csColumns}
                  rowKey={(r, i) => `${r.type}|${r.placeOfSupply}|${r.rate}|${i}`}
                />
              ) : null}
              {tab === "exp" ? (
                <>
                  <IcegatePanel
                    summary={report.icegate}
                    from={from}
                    to={to}
                    scope={scope}
                    includeUnapproved={includeUnapproved}
                  />
                  <ExpWorkingTable key={`exp|${scope}|${from}`} rows={report.exp} einvoices={einvoices} />
                  {report.icegate && report.icegate.notInErp.length > 0 ? (
                    <div className="border-t border-border">
                      <p className="bg-red-50 px-4 py-2 text-xs font-semibold text-red-800">
                        ICEGATE shipping bills with no ERP export invoice in this period (
                        {count.format(report.icegate.notInErp.length)})
                      </p>
                      <DataTable
                        key={`icegate-extra|${scope}|${from}`}
                        rows={report.icegate.notInErp}
                        columns={icegateExtraColumns}
                        rowKey={(r, i) => `${r.portCode}|${r.shippingBillNo}|${r.invoiceNo}|${i}`}
                      />
                    </div>
                  ) : null}
                </>
              ) : null}
              {tab === "cdnr" ? <CdnrWorkingTable key={`cdnr|${scope}|${from}`} rows={report.cdnr} einvoices={einvoices} /> : null}
              {tab === "cdnur" ? (
                <DataTable
                  key={`cdnur|${scope}|${from}`}
                  rows={report.cdnur}
                  columns={[
                    ...noteColumns(false),
                    ...(einvoices?.hasFile
                      ? [
                          {
                            header: "E-invoice",
                            cell: (r: Gstr1NoteRow) => {
                              const result =
                                einvoices.rows[einvoiceKey("cdnur", r.company, r.noteNo, r.erpNoteNo, r.noteType)];
                              return (
                                <span className={cn("inline-block rounded px-1.5 py-0.5", einvoiceTone(result))}>
                                  <EInvoiceCell row={result} />
                                </span>
                              );
                            },
                          },
                        ]
                      : []),
                  ]}
                  rowKey={(r, i) => `${r.company}|${r.noteType}|${r.noteNo}|${r.rate}|${i}`}
                />
              ) : null}
              {tab === "nil" ? (
                <DataTable
                  key={`nil|${scope}|${from}`}
                  rows={report.nil}
                  columns={nilColumns}
                  rowKey={(r) => r.description}
                />
              ) : null}
              {tab === "hsnB2b" ? <HsnPivotTable key={`hsnB2b|${scope}|${from}`} rows={report.hsnB2b} /> : null}
              {tab === "hsnB2c" ? <HsnPivotTable key={`hsnB2c|${scope}|${from}`} rows={report.hsnB2c} /> : null}
              {tab === "hsnSummary" ? (
                <HsnWorkingTable key={`hsnSummary|${scope}|${from}`} rows={report.hsnLines ?? []} />
              ) : null}
              {tab === "salesRegister" ? (
                <DataTable
                  key={`salesRegister|${scope}|${from}`}
                  rows={report.salesRegister ?? []}
                  columns={salesRegisterColumns}
                  rowKey={(r, i) => `${r.company}|${r.erpInvoiceNo}|${i}`}
                  rowClassName={(r) => r.gstr1Status !== "In GSTR-1" && "bg-amber-50/60"}
                />
              ) : null}
              {tab === "branchTransfer" ? (
                <DataTable
                  key={`branchTransfer|${scope}|${from}`}
                  rows={report.branchTransfers ?? []}
                  columns={salesRegisterColumns}
                  rowKey={(r, i) => `${r.company}|${r.erpInvoiceNo}|${i}`}
                />
              ) : null}
              {tab === "trialBalance" ? (
                <TrialBalanceView
                  key={`trialBalance|${scope}|${from}`}
                  rows={report.trialBalance ?? []}
                  ledgerRecon={report.ledgerRecon ?? []}
                />
              ) : null}
              {tab === "ledgerRecon" ? (
                <LedgerReconView key={`ledgerRecon|${scope}|${from}`} report={report} />
              ) : null}
              {tab === "docs" ? <DocView key={`docs|${scope}|${from}`} report={report} /> : null}
              {tab === "exceptions" ? <ExceptionsView key={`exc|${scope}|${from}`} exceptions={report.exceptions} /> : null}
            </div>
          </section>
        </>
      ) : null}
    </div>
  );
}
