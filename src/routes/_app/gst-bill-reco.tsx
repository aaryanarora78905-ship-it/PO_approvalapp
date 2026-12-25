import { useMemo, useState } from "react";
import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, CheckCircle2, Download, Eye, FileSpreadsheet, FileText, Globe2, HelpCircle, Loader2, Paperclip, Search, Square, X, XCircle } from "lucide-react";
import { Cell, Pie, PieChart, ResponsiveContainer, Sector, Tooltip } from "recharts";
import { toast } from "sonner";
import { DatePickerField } from "@/components/DatePickerField";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/lib/auth-context";
import { canAccessGstBillReco } from "@/lib/feature-flags";
import { downloadDmsFile, fetchDmsReferenceAttachments, formatFileSize } from "@/lib/dms-api";
import { cn } from "@/lib/utils";
import {
  changeGstJournalBillNo,
  exportGstBillReco,
  exportStoredGst2B,
  formatIsoDate,
  formatMoney,
  getGstBillCompanies,
  getGstErpVoucher,
  postGstJournalReversal,
  runGstBillReco,
  runGstBillRecoStored,
  saveGstRecoDecision,
  startGstPortalFetch,
  submitGstPortalCaptcha,
  submitGstPortalOtp,
  undoGstRecoDecision,
  type GstBillRecoResult,
  type GstBillRecoRow,
  type GstErpVoucherRef,
  type GstRecoDecision,
  type GstPortalStep,
} from "@/lib/gst-bill-reco-api";

export const Route = createFileRoute("/_app/gst-bill-reco")({
  head: () => ({ meta: [{ title: "GST Bill Reconciliation — PO Portal" }] }),
  component: GstBillRecoPage,
});

const PAGE_SIZE = 25;

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm transition-colors focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring";

type StatusFilter =
  | "issues"
  | "all"
  | "Matched"
  | "Date difference"
  | "Potential match"
  | "Mismatch"
  | "Missing in ERP"
  | "Missing in ERP, booked later"
  | "Missing in 2B"
  | "Related bill number"
  | "Asset voucher"
  | "Asset voucher, same date"
  | "Same amount, different bill"
  | "Reversal netted"
  | "Reversal of an earlier bill";

const REASON_FILTERS = ["Related bill number", "Asset voucher", "Asset voucher, same date", "Same amount, different bill", "Reversal netted", "Reversal of an earlier bill"] as const;

const PIE_COLORS = {
  Matched: "#16a34a",
  "Potential match": "#2563eb",
  Mismatch: "#ea580c",
  "Missing in ERP": "#dc2626",
  "Missing in ERP, booked later": "#0369a1",
  "Missing in 2B": "#7c3aed",
} as const;

function nextFinancialYear(isoDate: string) {
  const date = new Date(`${isoDate.slice(0, 10)}T00:00:00`);
  const startYear = date.getMonth() >= 3 ? date.getFullYear() + 1 : date.getFullYear();
  return `${startYear}-${String(startYear + 1).slice(-2)}`;
}

function todayIso() {
  const date = new Date();
  const month = String(date.getMonth() + 1).padStart(2, "0");
  const day = String(date.getDate()).padStart(2, "0");
  return `${date.getFullYear()}-${month}-${day}`;
}

function monthStartIso() {
  const date = new Date();
  const month = String(date.getMonth() + 1).padStart(2, "0");
  return `${date.getFullYear()}-${month}-01`;
}

function isAbortError(error: unknown) {
  return error instanceof Error && (error.name === "AbortError" || error.name === "CancelledError");
}

function statusClass(status: string) {
  if (status === "Matched") return "bg-emerald-500/15 text-emerald-700 dark:text-emerald-300";
  if (status === "Potential match") return "bg-blue-500/15 text-blue-700 dark:text-blue-300";
  if (status === "Mismatch") return "bg-amber-500/15 text-amber-700 dark:text-amber-300";
  if (status.startsWith("Missing in ERP, booked after")) return "bg-sky-500/15 text-sky-800 dark:text-sky-200";
  return "bg-rose-500/15 text-rose-700 dark:text-rose-300";
}

function bookedAfterRange(row: GstBillRecoRow, dateTo: string) {
  return row.status === "Missing in ERP" && !!row.voucherDate && row.voucherDate.slice(0, 10) > dateTo.slice(0, 10);
}

function bookedLaterLabel(dateTo: string) {
  return `Missing in ERP, booked after ${nextFinancialYear(dateTo)}`;
}

function GstBillRecoPage() {
  const { user } = useAuth();
  const navigate = useNavigate();
  const allowed = canAccessGstBillReco(user?.username);
  const queryClient = useQueryClient();
  const [company, setCompany] = useState("");
  const [dateFrom, setDateFrom] = useState(monthStartIso);
  const [dateTo, setDateTo] = useState(todayIso);
  const [tolerance, setTolerance] = useState("1");
  const [file, setFile] = useState<File | null>(null);
  const [submitted, setSubmitted] = useState<{
    file: File;
    companyName: string;
    dateFrom: string;
    dateTo: string;
    amountTolerance: number;
    username: string;
  } | null>(null);
  const [searchNonce, setSearchNonce] = useState(0);
  const [statusFilter, setStatusFilter] = useState<StatusFilter>("issues");
  const [helpOpen, setHelpOpen] = useState(false);
  const [billFilter, setBillFilter] = useState("");
  const [partyFilter, setPartyFilter] = useState("");
  const [gstFilter, setGstFilter] = useState("");
  const [page, setPage] = useState(1);
  const [exporting, setExporting] = useState(false);
  const [exportingTwoB, setExportingTwoB] = useState(false);
  const [selected, setSelected] = useState<GstBillRecoRow | null>(null);
  const [voucherRow, setVoucherRow] = useState<GstBillRecoRow | null>(null);
  const [portalStep, setPortalStep] = useState<GstPortalStep | null>(null);
  const [portalValue, setPortalValue] = useState("");
  const [portalBusy, setPortalBusy] = useState(false);
  const [portalResult, setPortalResult] = useState<GstBillRecoResult | null>(null);

  const companiesQuery = useQuery({
    queryKey: ["gst-bill-companies", user?.username],
    queryFn: () => getGstBillCompanies(user?.username ?? ""),
    enabled: allowed,
    staleTime: 30 * 60_000,
  });

  const recoQuery = useQuery({
    queryKey: ["gst-bill-reco", submitted, searchNonce],
    queryFn: ({ signal }) => runGstBillReco(submitted!, signal),
    enabled: !!submitted,
    staleTime: Infinity,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
  });

  const result = portalResult ?? recoQuery.data;
  const laterLabel = bookedLaterLabel(result?.dateTo ?? dateTo);
  const filtered = useMemo(() => filterRows(result?.rows ?? [], statusFilter, billFilter, partyFilter, gstFilter, result?.dateTo ?? dateTo), [
    result,
    statusFilter,
    billFilter,
    partyFilter,
    gstFilter,
    dateTo,
  ]);
  const pageCount = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
  const safePage = Math.min(page, pageCount);
  const pageRows = filtered.slice((safePage - 1) * PAGE_SIZE, safePage * PAGE_SIZE);

  function run() {
    if (!company.trim()) {
      toast.error("Select a company.");
      return;
    }
    if (!file) {
      toast.error("Upload the monthly 2B Excel file.");
      return;
    }
    setPage(1);
    setSelected(null);
    setPortalResult(null);
    setSubmitted({
      file,
      companyName: company.trim(),
      dateFrom,
      dateTo,
      amountTolerance: Number(tolerance) || 0,
      username: user?.username ?? "",
    });
    setSearchNonce((value) => value + 1);
  }

  function acceptPortalStep(next: GstPortalStep) {
    setPortalStep(next.status === "complete" ? null : next);
    setPortalValue("");
    if (next.result) {
      setPortalResult(next.result);
      setSubmitted(null);
      setPage(1);
      setSelected(null);
      toast.success(next.message || "GSTR-2B downloaded and reconciled.");
    } else if (next.status === "error") {
      toast.error(next.message);
    }
  }

  async function startPortalFetch() {
    if (!company.trim()) {
      toast.error("Select a company group.");
      return;
    }
    setPortalBusy(true);
    setPortalResult(null);
    try {
      acceptPortalStep(await startGstPortalFetch({
        companyName: company.trim(),
        dateFrom,
        dateTo,
        amountTolerance: Number(tolerance) || 0,
        username: user?.username ?? "",
      }));
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Could not start GST portal login.");
    } finally {
      setPortalBusy(false);
    }
  }

  async function continuePortalFetch() {
    if (!portalStep || !portalValue.trim()) return;
    setPortalBusy(true);
    try {
      const next = portalStep.status === "otp"
        ? await submitGstPortalOtp(portalStep.sessionId, portalValue.trim(), user?.username ?? "")
        : await submitGstPortalCaptcha(portalStep.sessionId, portalValue.trim(), user?.username ?? "");
      acceptPortalStep(next);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "GST portal request failed.");
    } finally {
      setPortalBusy(false);
    }
  }

  function abort() {
    void queryClient.cancelQueries({ queryKey: ["gst-bill-reco"] });
  }

  async function refreshResult() {
    if (!portalResult) {
      if (submitted) setSearchNonce((value) => value + 1);
      return;
    }
    try {
      setPortalResult(await runGstBillRecoStored({
        companyName: portalResult.companyName,
        dateFrom: portalResult.dateFrom.slice(0, 10),
        dateTo: portalResult.dateTo.slice(0, 10),
        amountTolerance: portalResult.amountTolerance,
        username: user?.username ?? "",
      }));
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Could not refresh the reconciliation.");
    }
  }

  async function downloadTwoB() {
    if (!company.trim()) {
      toast.error("Select a company group.");
      return;
    }
    setExportingTwoB(true);
    try {
      const blob = await exportStoredGst2B({
        companyName: company.trim(),
        dateFrom,
        dateTo,
        username: user?.username ?? "",
      });
      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      link.download = `gstr-2b-${dateFrom}-${dateTo}.xlsx`;
      link.click();
      URL.revokeObjectURL(url);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "2B export failed.");
    } finally {
      setExportingTwoB(false);
    }
  }

  async function download(current: GstBillRecoResult) {
    setExporting(true);
    try {
      const blob = await exportGstBillReco(current.rows, user?.username ?? "");
      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      link.download = `gst-bill-reco-${current.dateFrom.slice(0, 10)}.xlsx`;
      link.click();
      URL.revokeObjectURL(url);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Export failed.");
    } finally {
      setExporting(false);
    }
  }

  const loading = recoQuery.isFetching || portalBusy;
  const errorMessage = recoQuery.error && !isAbortError(recoQuery.error) ? (recoQuery.error as Error).message : "";

  if (!allowed) {
    return (
      <div className="mx-auto max-w-lg space-y-3 rounded-xl border border-border bg-card p-6 text-center">
        <h1 className="text-xl font-semibold">Restricted</h1>
        <p className="text-sm text-muted-foreground">GST Bill Reconciliation is only available to Prakash.</p>
        <Button variant="outline" onClick={() => navigate({ to: "/ledgers" })}>
          Back to ledgers
        </Button>
      </div>
    );
  }

  return (
    <div className="space-y-5">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <div>
        <h1 className="text-2xl font-semibold tracking-tight md:text-3xl">GST Bill Reconciliation</h1>
        <p className="mt-1 max-w-3xl text-sm text-muted-foreground">
          Fetch GSTR-2B from the GST portal, or upload the monthly workbook, and compare it with the ERP GST summary. Fetch from GST also stores the previous financial year, and the next financial year through October, because a bill booked in these months can have an invoice date in the earlier year and can appear in 2B after the range. ERP stays in the selected dates. Export 2B downloads the stored bills for that wider 2B window. A bill matches when the bill
          number and GSTIN agree. Slashes and dashes in the bill number are ignored, and the nearest date is used when the tax agrees. A related bill number, an asset voucher, an asset voucher on the same date, the same taxable value, or a reversal journal can also be paired, and the row says which rule was used. Bills booked in these months with an invoice date in the previous financial year are matched to the stored 2B for that year. Unmatched invoices from those earlier months, and unmatched invoices dated after the range, are left off this list. A 2B invoice dated in the range that was booked after the range stays Missing in ERP and shows that later booking date. The portal taxable value is compared with either ERP Other All value plus freight and C&amp;F. A matching GST amount is shown as a potential match when taxable differs. Each upload is saved. The summary can take a few minutes.
        </p>
        </div>
        <button
          type="button"
          onClick={() => setHelpOpen(true)}
          className="inline-flex h-10 shrink-0 items-center gap-2 rounded-md border border-input bg-card px-3 text-sm font-medium hover:bg-secondary"
        >
          <HelpCircle className="h-4 w-4" />
          How matching works
        </button>
      </div>

      <div className="grid gap-4 rounded-xl border border-border bg-card p-4 shadow-sm md:grid-cols-2 xl:grid-cols-6">
        <div className="space-y-1.5 xl:col-span-2">
          <Label htmlFor="gst-company">Company group</Label>
          <select id="gst-company" className={fieldClass} value={company} onChange={(event) => setCompany(event.target.value)}>
            <option value="">Select company group</option>
            {(companiesQuery.data ?? []).map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>From</Label>
          <DatePickerField value={dateFrom} onChange={setDateFrom} placeholder="From date" />
        </div>
        <div className="space-y-1.5">
          <Label>To</Label>
          <DatePickerField value={dateTo} onChange={setDateTo} placeholder="To date" />
        </div>
        <div className="space-y-1.5">
          <Label htmlFor="gst-tolerance">Taxable tolerance</Label>
          <Input id="gst-tolerance" className="bg-background shadow-sm" inputMode="decimal" value={tolerance} onChange={(event) => setTolerance(event.target.value)} />
        </div>
        <div className="space-y-1.5 xl:col-span-2">
          <Label htmlFor="gst-file">2B Excel</Label>
          <Input
            id="gst-file"
            className="bg-background shadow-sm"
            type="file"
            accept=".xlsx"
            onChange={(event) => setFile(event.target.files?.[0] ?? null)}
          />
        </div>
        <div className="flex flex-wrap items-end gap-2 xl:col-span-2">
          <Button type="button" onClick={run} disabled={loading}>
            {loading ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Search className="mr-2 h-4 w-4" />}
            Upload &amp; reconcile
          </Button>
          <Button type="button" variant="outline" onClick={() => void startPortalFetch()} disabled={loading}>
            {portalBusy ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Globe2 className="mr-2 h-4 w-4" />}
            Fetch from GST
          </Button>
          <Button type="button" variant="outline" onClick={() => void downloadTwoB()} disabled={loading || exportingTwoB}>
            {exportingTwoB ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Download className="mr-2 h-4 w-4" />}
            Export 2B
          </Button>
          {recoQuery.isFetching && (
            <Button type="button" variant="outline" onClick={abort}>
              <Square className="mr-2 h-4 w-4" />
              Abort
            </Button>
          )}
        </div>
      </div>

      {portalStep && (
        <div className="rounded-xl border border-primary/30 bg-card p-4 shadow-sm">
          <div className="flex flex-col gap-4 sm:flex-row sm:items-end">
            <div className="space-y-2">
              <div>
                <h2 className="text-sm font-semibold">
                  {portalStep.status === "otp" ? "GST portal OTP" : portalStep.status === "error" ? "GST portal error" : "GST portal CAPTCHA"}
                </h2>
                <p className="mt-1 text-xs text-muted-foreground">
                  {portalStep.message} {portalStep.gstin ? `GSTIN: ${portalStep.gstin}` : ""}
                </p>
              </div>
              {portalStep.status === "captcha" && portalStep.captchaImage && (
                <img
                  src={portalStep.captchaImage}
                  alt="GST portal CAPTCHA"
                  className="h-auto max-h-20 w-auto min-w-40 rounded-md border border-border bg-white"
                />
              )}
            </div>
            {portalStep.status !== "error" ? (
              <div className="flex flex-1 flex-col gap-2 sm:max-w-sm sm:flex-row sm:items-end">
                <div className="flex-1 space-y-1.5">
                  <Label htmlFor="gst-portal-value">{portalStep.status === "otp" ? "OTP" : "CAPTCHA"}</Label>
                  <Input
                    id="gst-portal-value"
                    value={portalValue}
                    onChange={(event) => setPortalValue(event.target.value)}
                    onKeyDown={(event) => {
                      if (event.key === "Enter") void continuePortalFetch();
                    }}
                    autoComplete="off"
                    inputMode={portalStep.status === "otp" ? "numeric" : "text"}
                    placeholder={portalStep.status === "otp" ? "Enter OTP" : "Enter CAPTCHA"}
                  />
                </div>
                <Button type="button" disabled={portalBusy || !portalValue.trim()} onClick={() => void continuePortalFetch()}>
                  {portalBusy && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
                  Continue
                </Button>
              </div>
            ) : (
              <Button type="button" variant="outline" onClick={() => void startPortalFetch()} disabled={portalBusy}>
                Start again
              </Button>
            )}
          </div>
        </div>
      )}

      {errorMessage && <p className="text-sm text-rose-600">{errorMessage}</p>}
      {result?.warning && <p className="text-sm text-amber-700 dark:text-amber-300">{result.warning}</p>}

      {result && (
        <>
          <Overview
            result={result}
            statusFilter={statusFilter}
            onFilter={(next) => {
              setStatusFilter(next);
              setPage(1);
            }}
          />

          <div className="flex flex-col gap-2 md:flex-row md:items-center">
            <select
              value={statusFilter}
              onChange={(event) => {
                setStatusFilter(event.target.value as StatusFilter);
                setPage(1);
              }}
              className="h-10 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm md:w-[28rem]"
            >
              <option value="issues">Problems only</option>
              <option value="all">All results</option>
              <option value="Matched">Matched</option>
              <option value="Date difference">Matched, date differs</option>
              <option value="Related bill number">Related bill number</option>
              <option value="Asset voucher">Asset voucher</option>
              <option value="Asset voucher, same date">Asset voucher, same date</option>
              <option value="Same amount, different bill">Same amount, different bill</option>
              <option value="Reversal netted">Reversal netted</option>
              <option value="Reversal of an earlier bill">Reversal of an earlier bill</option>
              <option value="Potential match">Potential match</option>
              <option value="Mismatch">Mismatch</option>
              <option value="Missing in ERP">Missing in ERP</option>
              <option value="Missing in ERP, booked later">{laterLabel}</option>
              <option value="Missing in 2B">Missing in 2B</option>
            </select>
            <Button type="button" variant="outline" disabled={exporting} onClick={() => download(result)}>
              {exporting ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Download className="mr-2 h-4 w-4" />}
              Export Excel
            </Button>
            <p className="text-sm text-muted-foreground">
              Click a slice or a row. The Excel file still contains every result.
            </p>
          </div>

          <div className="overflow-x-auto rounded-xl border border-border bg-card shadow-sm">
            <table className="w-full min-w-[1320px] border-collapse text-sm">
              <thead>
                <tr className="border-b border-border bg-card text-left whitespace-nowrap">
                  <th className="min-w-[140px] px-4 py-3 font-medium">Status</th>
                  <th className="min-w-[130px] px-4 py-3 font-medium">Bill no</th>
                  <th className="min-w-[125px] px-4 py-3 font-medium">Bill date</th>
                  <th className="min-w-[165px] px-4 py-3 font-medium">GSTIN</th>
                  <th className="min-w-[250px] px-4 py-3 font-medium">Party</th>
                  <th className="min-w-[130px] px-4 py-3 text-right font-medium">ERP taxable</th>
                  <th className="min-w-[130px] px-4 py-3 text-right font-medium">2B taxable</th>
                  <th className="min-w-[125px] px-4 py-3 text-right font-medium">Difference</th>
                  <th className="min-w-[110px] px-4 py-3 font-medium">2B period</th>
                  <th className="min-w-[150px] px-4 py-3 font-medium">Voucher</th>
                </tr>
                <tr className="border-b border-border bg-card">
                  <th />
                  <th className="px-2 py-1.5">
                    <Input value={billFilter} onChange={(event) => { setBillFilter(event.target.value); setPage(1); }} placeholder="Filter" className="h-8 bg-background" />
                  </th>
                  <th />
                  <th className="px-2 py-1.5">
                    <Input value={gstFilter} onChange={(event) => { setGstFilter(event.target.value); setPage(1); }} placeholder="Filter" className="h-8 bg-background" />
                  </th>
                  <th className="px-2 py-1.5">
                    <Input value={partyFilter} onChange={(event) => { setPartyFilter(event.target.value); setPage(1); }} placeholder="Filter" className="h-8 bg-background" />
                  </th>
                  <th colSpan={5} />
                </tr>
              </thead>
              <tbody>
                {pageRows.map((row, index) => (
                  <tr
                    key={`${row.billNo}-${row.gstNo}-${row.voucherNo}-${index}`}
                    className={cn(
                      "cursor-pointer border-b border-border/70 hover:bg-muted/60",
                      row.dateDiffers && "bg-amber-500/10",
                    )}
                    onClick={() => setSelected(row)}
                  >
                    <td className="whitespace-nowrap px-4 py-3">
                      <div className="flex flex-col items-start gap-1">
                        <span className={`inline-flex whitespace-nowrap rounded-full px-2.5 py-1 text-xs font-medium ${statusClass(bookedAfterRange(row, result.dateTo) ? laterLabel : row.status)}`}>{bookedAfterRange(row, result.dateTo) ? laterLabel : row.status}</span>
                        {row.dateDiffers && (
                          <span className="inline-flex whitespace-nowrap rounded-full bg-amber-500/20 px-2.5 py-1 text-xs font-medium text-amber-800 dark:text-amber-200">Date differs</span>
                        )}
                        {row.matchReason && (
                          <span className="inline-flex whitespace-nowrap rounded-full bg-sky-500/15 px-2.5 py-1 text-xs font-medium text-sky-800 dark:text-sky-200">{row.matchReason}</span>
                        )}
                        {row.decision && (
                          <span
                            className="inline-flex whitespace-nowrap rounded-full bg-violet-500/15 px-2.5 py-1 text-xs font-medium text-violet-800 dark:text-violet-200"
                            title={reviewTitle(row)}
                          >
                            {decisionLabel(row)}
                          </span>
                        )}
                      </div>
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 font-medium">
                      <div>{row.billNo}</div>
                      {row.twoBBillNo && row.twoBBillNo.toLowerCase() !== row.billNo.toLowerCase() && (
                        <div className="text-xs font-medium text-sky-800 dark:text-sky-200">2B {row.twoBBillNo}</div>
                      )}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3">
                      <div>{formatIsoDate(row.billDate)}</div>
                      {row.dateDiffers && (
                        <div className="text-xs font-medium text-amber-800 dark:text-amber-200">2B {formatIsoDate(row.twoBBillDate)}</div>
                      )}
                      {row.status === "Missing in ERP" && row.voucherDate && (
                        <div className="text-xs font-medium text-sky-800 dark:text-sky-200">Booked {formatIsoDate(row.voucherDate)}</div>
                      )}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3">{row.gstNo}</td>
                    <td className="max-w-[250px] truncate whitespace-nowrap px-4 py-3" title={row.party}>{row.party}</td>
                    <td className="whitespace-nowrap px-4 py-3 text-right tabular-nums">{formatMoney(row.erpTaxable)}</td>
                    <td className="whitespace-nowrap px-4 py-3 text-right tabular-nums">{formatMoney(row.twoBTaxable)}</td>
                    <td className="whitespace-nowrap px-4 py-3 text-right tabular-nums">{formatMoney(row.difference)}</td>
                    <td className="whitespace-nowrap px-4 py-3">{row.twoBPeriod}</td>
                    <td className="whitespace-nowrap px-4 py-3">
                      <div className="flex items-center gap-2 whitespace-nowrap">
                        <span>{row.voucherNo}</span>
                        {row.erpVouchers.length > 0 && (
                          <button
                            type="button"
                            className="inline-flex h-7 items-center gap-1 rounded-md border border-border bg-background px-2 text-xs font-medium text-primary hover:bg-accent"
                            onClick={(event) => {
                              event.stopPropagation();
                              setVoucherRow(row);
                            }}
                            title={row.erpVouchers.length === 1 ? "View ERP voucher" : `View ${row.erpVouchers.length} ERP vouchers`}
                          >
                            <Eye className="h-3.5 w-3.5" />
                            {row.erpVouchers.length > 1 && row.erpVouchers.length}
                          </button>
                        )}
                        {row.attachmentCount > 0 && (
                          <button
                            type="button"
                            className="inline-flex h-7 items-center gap-1 rounded-md border border-border bg-background px-2 text-xs font-medium text-primary hover:bg-accent"
                            onClick={(event) => {
                              event.stopPropagation();
                              setSelected(row);
                            }}
                            title={`Open ${row.attachmentCount} attachment${row.attachmentCount === 1 ? "" : "s"}`}
                          >
                            <Paperclip className="h-3.5 w-3.5" />
                            {row.attachmentCount}
                          </button>
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
                {pageRows.length === 0 && (
                  <tr>
                    <td colSpan={10} className="px-3 py-8 text-center text-muted-foreground">
                      No rows for this filter.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>

          <div className="flex items-center justify-between text-sm text-muted-foreground">
            <span>
              {filtered.length === 0 ? "0" : `${(safePage - 1) * PAGE_SIZE + 1}–${Math.min(safePage * PAGE_SIZE, filtered.length)}`} of {filtered.length}
            </span>
            <div className="flex gap-2">
              <Button type="button" variant="outline" size="sm" disabled={safePage <= 1} onClick={() => setPage(safePage - 1)}>
                Prev
              </Button>
              <Button type="button" variant="outline" size="sm" disabled={safePage >= pageCount} onClick={() => setPage(safePage + 1)}>
                Next
              </Button>
            </div>
          </div>
          {selected && (
            <BillSheet
              row={selected}
              dateTo={result.dateTo}
              groupName={result.companyName}
              username={user?.username ?? ""}
              onClose={() => setSelected(null)}
              onViewVouchers={() => setVoucherRow(selected)}
              onDecided={async () => {
                setSelected(null);
                await refreshResult();
              }}
            />
          )}
          {voucherRow && (
            <VoucherDialog
              vouchers={voucherRow.erpVouchers}
              username={user?.username ?? ""}
              onClose={() => setVoucherRow(null)}
              onErpChanged={refreshResult}
            />
          )}
        </>
      )}
      {helpOpen && <HelpDrawer onClose={() => setHelpOpen(false)} />}
    </div>
  );
}

function filterRows(rows: GstBillRecoRow[], status: StatusFilter, bill: string, party: string, gst: string, dateTo: string) {
  const billText = bill.trim().toLowerCase();
  const partyText = party.trim().toLowerCase();
  const gstText = gst.trim().toLowerCase();
  const rangeEnd = dateTo.slice(0, 10);
  return rows.filter((row) => {
    if (status === "issues" && row.status === "Matched") return false;
    if (status === "Date difference" && !(row.status === "Matched" && row.dateDiffers)) return false;
    if (status === "Missing in ERP" && (row.status !== "Missing in ERP" || bookedAfterRange(row, rangeEnd))) return false;
    if (status === "Missing in ERP, booked later" && !bookedAfterRange(row, rangeEnd)) return false;
    if ((REASON_FILTERS as readonly string[]).includes(status) && row.matchReason !== status) return false;
    if (
      status !== "issues" &&
      status !== "all" &&
      status !== "Date difference" &&
      status !== "Missing in ERP" &&
      status !== "Missing in ERP, booked later" &&
      !(REASON_FILTERS as readonly string[]).includes(status) &&
      row.status !== status
    ) return false;
    if (billText && !row.billNo.toLowerCase().includes(billText)) return false;
    if (partyText && !row.party.toLowerCase().includes(partyText)) return false;
    if (gstText && !row.gstNo.toLowerCase().includes(gstText)) return false;
    return true;
  });
}

function Overview({
  result,
  statusFilter,
  onFilter,
}: {
  result: GstBillRecoResult;
  statusFilter: StatusFilter;
  onFilter: (next: StatusFilter) => void;
}) {
  const bookedLater = result.rows.filter((row) => bookedAfterRange(row, result.dateTo)).length;
  const missingInErp = result.missingInErp - bookedLater;
  const laterLabel = bookedLaterLabel(result.dateTo);
  const slices = [
    { key: "Matched" as const, name: "Matched", value: result.matched, filter: "Matched" as StatusFilter, tone: "success" as const, icon: CheckCircle2, hint: "Bill number and GSTIN agree" },
    { key: "Potential match" as const, name: "Potential match", value: result.potentialMatch, filter: "Potential match" as StatusFilter, tone: "primary" as const, icon: Search, hint: "Bill and GST agree; taxable differs" },
    { key: "Mismatch" as const, name: "Mismatch", value: result.mismatch, filter: "Mismatch" as StatusFilter, tone: "warning" as const, icon: AlertTriangle, hint: "Same bill. Taxable differs." },
    { key: "Missing in ERP" as const, name: "Missing in ERP", value: missingInErp, filter: "Missing in ERP" as StatusFilter, tone: "danger" as const, icon: XCircle, hint: "On the 2B file only" },
    { key: "Missing in ERP, booked later" as const, name: laterLabel, value: bookedLater, filter: "Missing in ERP, booked later" as StatusFilter, tone: "primary" as const, icon: Search, hint: "Booked after the selected range" },
    { key: "Missing in 2B" as const, name: "Missing in 2B", value: result.missingIn2B, filter: "Missing in 2B" as StatusFilter, tone: "muted" as const, icon: FileSpreadsheet, hint: "In the ERP summary only" },
  ];
  const total = slices.reduce((sum, slice) => sum + slice.value, 0);
  const pieData = slices
    .filter((slice) => slice.value > 0)
    .map((slice) => ({ ...slice, percent: total === 0 ? 0 : (slice.value / total) * 100 }));
  const highlight = statusFilter !== "issues" && statusFilter !== "all";
  const [hoverIndex, setHoverIndex] = useState<number | null>(null);

  function apply(next: StatusFilter) {
    onFilter(statusFilter === next ? "all" : next);
  }

  function sliceActive(filter: StatusFilter) {
    return statusFilter === filter;
  }

  return (
    <div className="rounded-xl border border-border bg-card p-4 shadow-sm md:p-6">
      <div className="grid items-center gap-5 lg:grid-cols-[1fr_minmax(280px,360px)_1fr]">
        <div className="space-y-3">
          <StatCard label="Portal bills saved" value={result.savedRows} description="Stored from the 2B upload" icon={FileSpreadsheet} />
          <StatCard label="Matched" value={result.matched} description="Bill number and GSTIN agree" tone="success" icon={CheckCircle2} active={statusFilter === "Matched"} onClick={() => apply("Matched")} />
          <button
            type="button"
            onClick={() => apply("Date difference")}
            className={cn(
              "w-full rounded-lg border px-3 py-2 text-left text-xs transition",
              statusFilter === "Date difference"
                ? "border-amber-500/50 bg-amber-500/15 font-medium text-amber-900 dark:text-amber-100"
                : "border-amber-500/30 bg-amber-500/10 text-amber-900 hover:bg-amber-500/15 dark:text-amber-100",
            )}
          >
            <span className="font-semibold tabular-nums">{result.dateDifference.toLocaleString("en-IN")}</span> matched with a different date
          </button>
          {REASON_FILTERS.map((reason) => {
            const count = result.rows.filter((row) => row.matchReason === reason).length;
            if (count === 0) return null;
            return (
              <button
                key={reason}
                type="button"
                onClick={() => apply(reason)}
                className={cn(
                  "w-full rounded-lg border px-3 py-2 text-left text-xs transition",
                  statusFilter === reason
                    ? "border-sky-500/50 bg-sky-500/15 font-medium text-sky-950 dark:text-sky-100"
                    : "border-sky-500/30 bg-sky-500/10 text-sky-950 hover:bg-sky-500/15 dark:text-sky-100",
                )}
              >
                <span className="font-semibold tabular-nums">{count.toLocaleString("en-IN")}</span> {reason.toLowerCase()}
              </button>
            );
          })}
          <StatCard label="Potential match" value={result.potentialMatch} description="Bill and GST agree; taxable differs" icon={Search} active={statusFilter === "Potential match"} onClick={() => apply("Potential match")} />
          <StatCard label="Mismatch" value={result.mismatch} description="Same bill. Taxable differs." tone="warning" icon={AlertTriangle} active={statusFilter === "Mismatch"} onClick={() => apply("Mismatch")} />
        </div>
        <div className="flex flex-col items-center">
          <div className="mb-3 text-center">
            <div className="inline-flex flex-col items-center gap-1.5">
              <h2 className="text-lg font-semibold tracking-tight text-foreground sm:text-xl">Reconciliation Overview</h2>
              <div className="h-0.5 w-12 rounded-full bg-gradient-to-r from-transparent via-primary to-transparent" />
            </div>
          </div>
          <div className="relative mx-auto h-64 w-full max-w-[300px] sm:h-72 sm:max-w-[340px]">
            {pieData.length === 0 ? (
              <div className="flex h-full items-center justify-center text-xs text-muted-foreground">No data</div>
            ) : (
              <>
                <ResponsiveContainer width="100%" height="100%">
                  <PieChart>
                    <Pie
                      data={pieData}
                      dataKey="value"
                      nameKey="name"
                      cx="50%"
                      cy="50%"
                      innerRadius="58%"
                      outerRadius="82%"
                      paddingAngle={3}
                      cornerRadius={4}
                      stroke="hsl(var(--card))"
                      strokeWidth={3}
                      style={{ cursor: "pointer", outline: "none" }}
                      activeIndex={hoverIndex ?? undefined}
                      activeShape={renderShinySlice}
                      onMouseEnter={(_, index) => setHoverIndex(index)}
                      onMouseLeave={() => setHoverIndex(null)}
                      onClick={(_, index) => {
                        const slice = pieData[index];
                        if (slice) apply(slice.filter);
                      }}
                    >
                      {pieData.map((entry, index) => {
                        const selected = sliceActive(entry.filter);
                        const dimmed = highlight && !selected && hoverIndex !== index;
                        return (
                          <Cell
                            key={entry.key}
                            fill={PIE_COLORS[entry.key]}
                            opacity={dimmed ? 0.32 : 1}
                            style={{
                              cursor: "pointer",
                              outline: "none",
                              transition: "opacity 160ms ease",
                              filter: selected ? `drop-shadow(0 0 8px ${PIE_COLORS[entry.key]}88)` : undefined,
                            }}
                          />
                        );
                      })}
                    </Pie>
                    <Tooltip cursor={false} content={<PieTooltipBox />} wrapperStyle={{ outline: "none", zIndex: 40 }} />
                  </PieChart>
                </ResponsiveContainer>
                <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center text-center">
                  <div className="text-3xl font-semibold tabular-nums tracking-tight sm:text-4xl">{total.toLocaleString("en-IN")}</div>
                  <div className="mt-1 max-w-[8rem] text-[11px] leading-snug text-muted-foreground">Compared result rows</div>
                </div>
              </>
            )}
          </div>
          <ul className="mt-3 flex flex-wrap items-center justify-center gap-x-4 gap-y-2">
            {pieData.map((entry, index) => {
              const active = sliceActive(entry.filter);
              const hovered = hoverIndex === index;
              return (
                <li key={entry.key}>
                  <button
                    type="button"
                    onMouseEnter={() => setHoverIndex(index)}
                    onMouseLeave={() => setHoverIndex(null)}
                    onClick={() => apply(entry.filter)}
                    className={cn(
                      "inline-flex items-center gap-2 rounded-full border px-2.5 py-1 text-xs transition",
                      active || hovered ? "border-foreground/30 bg-secondary font-medium" : "border-transparent hover:bg-secondary/70",
                    )}
                  >
                    <span
                      className="h-2.5 w-2.5 rounded-full transition"
                      style={{
                        backgroundColor: PIE_COLORS[entry.key],
                        boxShadow: hovered || active ? `0 0 8px ${PIE_COLORS[entry.key]}` : undefined,
                      }}
                    />
                    <span>{entry.name}</span>
                    <span className="tabular-nums text-muted-foreground">{entry.percent.toFixed(1)}%</span>
                  </button>
                </li>
              );
            })}
          </ul>
          <p className="mt-2 text-center text-[11px] text-muted-foreground">Click a slice or legend item to filter · click again to reset</p>
        </div>
        <div className="space-y-3">
          <StatCard label="ERP rows" value={result.erpRows} description="GST summary rows in this search" icon={FileSpreadsheet} />
          <StatCard label="Missing in ERP" value={missingInErp} description="On the 2B file only" tone="danger" icon={XCircle} active={statusFilter === "Missing in ERP"} onClick={() => apply("Missing in ERP")} />
          <StatCard label={laterLabel} value={bookedLater} description="Booked after the selected range" tone="primary" icon={Search} active={statusFilter === "Missing in ERP, booked later"} onClick={() => apply("Missing in ERP, booked later")} />
          <StatCard label="Missing in 2B" value={result.missingIn2B} description="In the ERP summary only" tone="muted" icon={FileSpreadsheet} active={statusFilter === "Missing in 2B"} onClick={() => apply("Missing in 2B")} />
        </div>
      </div>
    </div>
  );
}

function renderShinySlice(props: {
  cx?: number;
  cy?: number;
  innerRadius?: number;
  outerRadius?: number;
  startAngle?: number;
  endAngle?: number;
  fill?: string;
}) {
  const { cx = 0, cy = 0, innerRadius = 0, outerRadius = 0, startAngle = 0, endAngle = 0, fill = "#16a34a" } = props;
  return (
    <g style={{ outline: "none" }}>
      <Sector
        cx={cx}
        cy={cy}
        innerRadius={outerRadius + 6}
        outerRadius={outerRadius + 12}
        startAngle={startAngle}
        endAngle={endAngle}
        fill={fill}
        opacity={0.28}
        style={{ filter: "blur(0.5px)" }}
      />
      <Sector
        cx={cx}
        cy={cy}
        innerRadius={Math.max(0, innerRadius - 2)}
        outerRadius={outerRadius + 8}
        startAngle={startAngle}
        endAngle={endAngle}
        fill={fill}
        stroke={fill}
        strokeWidth={1}
        style={{ filter: `drop-shadow(0 0 12px ${fill}) brightness(1.18)` }}
      />
      <Sector
        cx={cx}
        cy={cy}
        innerRadius={outerRadius - 10}
        outerRadius={outerRadius + 2}
        startAngle={startAngle}
        endAngle={endAngle}
        fill="#ffffff"
        opacity={0.22}
      />
    </g>
  );
}

function PieTooltipBox({ active, payload }: { active?: boolean; payload?: Array<{ payload: { key: keyof typeof PIE_COLORS; name: string; value: number; percent: number } }> }) {
  if (!active || !payload?.[0]) return null;
  const item = payload[0].payload;
  return (
    <div className="min-w-[150px] rounded-lg border border-border bg-popover px-3 py-2.5 text-popover-foreground shadow-lg">
      <div className="flex items-center gap-2">
        <span className="h-2.5 w-2.5 shrink-0 rounded-full" style={{ backgroundColor: PIE_COLORS[item.key] }} />
        <span className="text-xs font-semibold">{item.name}</span>
      </div>
      <div className="mt-1.5 flex items-baseline justify-between gap-4 text-sm">
        <span className="font-semibold tabular-nums">{item.value.toLocaleString("en-IN")}</span>
        <span className="text-xs tabular-nums text-muted-foreground">{item.percent.toFixed(1)}%</span>
      </div>
    </div>
  );
}

function StatCard({
  label,
  value,
  description,
  tone,
  icon: Icon,
  active,
  onClick,
}: {
  label: string;
  value: number;
  description: string;
  tone?: "success" | "warning" | "danger" | "muted" | "primary";
  icon: typeof CheckCircle2;
  active?: boolean;
  onClick?: () => void;
}) {
  const surface =
    tone === "success"
      ? "border-success/35 bg-gradient-to-br from-success/20 via-success/10 to-card"
      : tone === "warning"
        ? "border-warning/35 bg-gradient-to-br from-warning/20 via-warning/10 to-card"
        : tone === "danger"
          ? "border-destructive/35 bg-gradient-to-br from-destructive/20 via-destructive/10 to-card"
          : tone === "muted"
            ? "border-border bg-gradient-to-br from-secondary via-secondary/60 to-card"
            : "border-primary/35 bg-gradient-to-br from-primary/20 via-primary/10 to-card";
  const iconWrap =
    tone === "success"
      ? "bg-success text-success-foreground"
      : tone === "warning"
        ? "bg-warning text-warning-foreground"
        : tone === "danger"
          ? "bg-destructive text-destructive-foreground"
          : tone === "muted"
            ? "bg-muted-foreground text-background"
            : "bg-primary text-primary-foreground";
  return (
    <button
      type="button"
      onClick={onClick}
      className={cn(
        "w-full rounded-xl border p-4 text-left shadow-sm transition hover:-translate-y-0.5 hover:shadow-md",
        surface,
        active && "ring-2 ring-offset-2 ring-offset-background ring-primary/40",
        !onClick && "cursor-default hover:translate-y-0",
      )}
    >
      <div className="flex items-start gap-3">
        <div className={cn("flex h-11 w-11 shrink-0 items-center justify-center rounded-xl", iconWrap)}>
          <Icon className="h-5 w-5" />
        </div>
        <div>
          <div className="text-[11px] font-semibold uppercase tracking-wide text-foreground/70">{label}</div>
          <div className="mt-1 text-2xl font-bold tabular-nums">{value.toLocaleString("en-IN")}</div>
          <p className="mt-1 text-[11px] text-muted-foreground">{description}</p>
        </div>
      </div>
    </button>
  );
}

function decisionLabel(row: GstBillRecoRow) {
  if (row.decision === "Matched") return "Matched after review";
  if (row.decision === "Mismatch") return "Mismatch after review";
  if (row.decision === "Missing") return "Split after review";
  return "Reviewed";
}

function reviewTitle(row: GstBillRecoRow) {
  const by = row.decisionBy ? ` by ${row.decisionBy}` : "";
  const reason = row.decisionReason ? ` Reason: ${row.decisionReason}` : "";
  return `${decisionLabel(row)}${by}.${reason}`.trim();
}

function BillSheet({
  row,
  dateTo,
  groupName,
  username,
  onClose,
  onViewVouchers,
  onDecided,
}: {
  row: GstBillRecoRow;
  dateTo: string;
  groupName: string;
  username: string;
  onClose: () => void;
  onViewVouchers: () => void;
  onDecided: () => Promise<void>;
}) {
  const [downloadingFile, setDownloadingFile] = useState<number | null>(null);
  const [decisionReason, setDecisionReason] = useState("");
  const [deciding, setDeciding] = useState(false);

  async function decide(decision: GstRecoDecision | null) {
    setDeciding(true);
    try {
      const message = decision
        ? await saveGstRecoDecision(groupName, row, decision, decisionReason.trim(), username)
        : await undoGstRecoDecision(groupName, row, username);
      toast.success(message);
      await onDecided();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Could not save the decision.");
    } finally {
      setDeciding(false);
    }
  }
  const attachments = useQuery({
    queryKey: ["dms-reference-attachments", row.dmsRefType, row.dmsRefEntryNo],
    queryFn: () => fetchDmsReferenceAttachments(row.dmsRefType, row.dmsRefEntryNo),
    enabled: row.attachmentCount > 0 && !!row.dmsRefType && !!row.dmsRefEntryNo,
    staleTime: 10 * 60_000,
  });
  const twoBCgst = row.twoBCgstSgst == null ? null : row.twoBCgstSgst / 2;

  async function downloadAttachment(fileId: number, fileName: string) {
    setDownloadingFile(fileId);
    try {
      await downloadDmsFile(fileId, fileName);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Could not download attachment.");
    } finally {
      setDownloadingFile(null);
    }
  }

  const fields: { label: string; erp: string; portal: string }[] = [
    { label: "Bill no", erp: row.status === "Missing in ERP" ? "—" : row.billNo || "—", portal: row.status === "Missing in 2B" ? "—" : row.twoBBillNo || row.billNo || "—" },
    { label: "Bill date", erp: formatIsoDate(row.billDate) || "—", portal: formatIsoDate(row.twoBBillDate ?? row.billDate) || "—" },
    { label: "GSTIN", erp: row.gstNo || "—", portal: row.gstNo || "—" },
    { label: "Party", erp: row.party || "—", portal: row.party || "—" },
    { label: "Taxable", erp: formatMoney(row.erpTaxable) || "—", portal: formatMoney(row.twoBTaxable) || "—" },
    { label: "IGST", erp: formatMoney(row.igst) || "—", portal: formatMoney(row.twoBIgst) || "—" },
    { label: "CGST / SGST", erp: [formatMoney(row.cgst), formatMoney(row.sgst)].filter(Boolean).join(" / ") || "—", portal: twoBCgst == null ? "—" : `${formatMoney(twoBCgst)} / ${formatMoney(twoBCgst)}` },
    { label: "Voucher", erp: [row.voucherType, row.voucherNo].filter(Boolean).join(" ") || "—", portal: row.documentType || "—" },
    { label: "Voucher date", erp: formatIsoDate(row.voucherDate) || "—", portal: "—" },
    { label: "2B period", erp: "—", portal: row.twoBPeriod || "—" },
    { label: "Difference", erp: formatMoney(row.difference) || "—", portal: formatMoney(row.difference) || "—" },
  ];
  return (
    <div className="fixed inset-0 z-50 flex justify-end bg-black/40" onClick={onClose}>
      <div className="h-full w-full max-w-xl overflow-y-auto border-l border-border bg-card p-5 shadow-xl" onClick={(event) => event.stopPropagation()}>
        <div className="flex items-start justify-between gap-3">
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${statusClass(bookedAfterRange(row, dateTo) ? bookedLaterLabel(dateTo) : row.status)}`}>{bookedAfterRange(row, dateTo) ? bookedLaterLabel(dateTo) : row.status}</span>
              {row.dateDiffers && (
                <span className="rounded-full bg-amber-500/20 px-2 py-0.5 text-xs font-medium text-amber-800 dark:text-amber-200">Date differs</span>
              )}
              {row.matchReason && (
                <span className="rounded-full bg-sky-500/15 px-2 py-0.5 text-xs font-medium text-sky-800 dark:text-sky-200">{row.matchReason}</span>
              )}
              {row.decision && (
                <span className="rounded-full bg-violet-500/15 px-2 py-0.5 text-xs font-medium text-violet-800 dark:text-violet-200" title={reviewTitle(row)}>
                  {decisionLabel(row)}
                </span>
              )}
            </div>
            <h2 className="mt-2 text-lg font-semibold">{row.billNo || "Bill"}</h2>
            <p className="text-sm text-muted-foreground">{row.party}</p>
          </div>
          <button type="button" onClick={onClose} className="rounded-md border border-border p-2 text-muted-foreground hover:text-foreground" aria-label="Close">
            <X className="h-4 w-4" />
          </button>
        </div>
        <table className="mt-5 w-full text-sm">
          <thead>
            <tr className="border-b border-border text-left text-xs uppercase tracking-wide text-muted-foreground">
              <th className="py-2 pr-3">Field</th>
              <th className="py-2 pr-3">ERP</th>
              <th className="py-2">2B</th>
            </tr>
          </thead>
          <tbody>
            {fields.map((field) => (
              <tr key={field.label} className={cn("border-b border-border/70", field.label === "Bill date" && row.dateDiffers && "bg-amber-500/10", field.label === "Bill no" && row.matchReason && "bg-sky-500/10")}>
                <td className="py-2 pr-3 text-muted-foreground">{field.label}</td>
                <td className="py-2 pr-3">{field.erp}</td>
                <td className="py-2">{field.portal}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {row.status === "Potential match" && row.decisionKey && !row.decision && (
          <section className="mt-5 space-y-3 rounded-lg border border-border p-3">
            <div>
              <h3 className="text-sm font-semibold">Decide this potential match</h3>
              <p className="mt-0.5 text-xs text-muted-foreground">
                Saved for this pair and applied on every run until either side's bill or amounts change. Missing splits it into Missing in 2B and Missing in ERP.
              </p>
            </div>
            <Input value={decisionReason} onChange={(event) => setDecisionReason(event.target.value)} maxLength={500} placeholder="Reason (optional)" />
            <div className="flex flex-wrap gap-2">
              <Button size="sm" onClick={() => decide("Matched")} disabled={deciding}>
                <CheckCircle2 className="mr-1.5 h-4 w-4" /> Matched
              </Button>
              <Button size="sm" variant="outline" onClick={() => decide("Mismatch")} disabled={deciding}>
                <XCircle className="mr-1.5 h-4 w-4" /> Mismatch
              </Button>
              <Button size="sm" variant="outline" onClick={() => decide("Missing")} disabled={deciding}>
                <AlertTriangle className="mr-1.5 h-4 w-4" /> Missing
              </Button>
              {deciding && <Loader2 className="h-4 w-4 animate-spin self-center text-muted-foreground" />}
            </div>
          </section>
        )}
        {row.decision && row.decisionKey && (
          <section className="mt-5 flex items-center gap-3 rounded-lg border border-violet-500/40 bg-violet-500/5 p-3 text-sm">
            <span className="mr-auto">
              {decisionLabel(row)}
              {row.decisionBy ? ` by ${row.decisionBy}` : ""}.
              {row.decisionReason ? ` Reason: ${row.decisionReason}` : ""}
            </span>
            <Button size="sm" variant="outline" onClick={() => decide(null)} disabled={deciding}>
              {deciding && <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />}
              Undo
            </Button>
          </section>
        )}
        {row.erpVouchers.length > 0 && (
          <section className="mt-5 rounded-lg border border-border">
            <header className="flex items-center gap-2 border-b border-border px-3 py-2.5">
              <Eye className="h-4 w-4 text-primary" />
              <h3 className="text-sm font-semibold">ERP vouchers</h3>
              <Button type="button" variant="outline" size="sm" className="ml-auto" onClick={onViewVouchers}>
                View details
              </Button>
            </header>
            <ul className="divide-y divide-border/60 text-sm">
              {row.erpVouchers.map((voucher, at) => (
                <li key={`${voucher.source}-${voucher.voucherNo}-${voucher.voucherDate}-${at}`} className="flex items-center justify-between gap-3 px-3 py-2">
                  <span className="font-medium">{voucherLabel(voucher)}</span>
                  <span className="text-muted-foreground">{formatIsoDate(voucher.voucherDate)}</span>
                </li>
              ))}
            </ul>
          </section>
        )}
        {row.attachmentCount > 0 && (
          <section className="mt-5 rounded-lg border border-border">
            <header className="flex items-center gap-2 border-b border-border px-3 py-2.5">
              <Paperclip className="h-4 w-4 text-primary" />
              <h3 className="text-sm font-semibold">ERP attachments</h3>
              <span className="ml-auto rounded-full bg-primary/10 px-2 py-0.5 text-[10px] font-semibold text-primary">
                {row.attachmentCount}
              </span>
            </header>
            <div className="space-y-2 p-3">
              {attachments.isLoading && (
                <p className="flex items-center gap-2 text-sm text-muted-foreground">
                  <Loader2 className="h-4 w-4 animate-spin" /> Loading attachments…
                </p>
              )}
              {attachments.isError && <p className="text-sm text-destructive">Could not load voucher attachments.</p>}
              {attachments.data?.files.map((file) => (
                <div key={file.fileId} className="flex items-center gap-3 rounded-md border border-border/60 bg-muted/20 px-3 py-2">
                  <FileText className="h-4 w-4 shrink-0 text-primary" />
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-medium">{file.fileName}</p>
                    <p className="text-[11px] text-muted-foreground">{formatFileSize(file.fileSize)}</p>
                  </div>
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    disabled={downloadingFile === file.fileId}
                    onClick={() => void downloadAttachment(file.fileId, file.fileName)}
                  >
                    {downloadingFile === file.fileId ? <Loader2 className="mr-1.5 h-3.5 w-3.5 animate-spin" /> : <Download className="mr-1.5 h-3.5 w-3.5" />}
                    Download
                  </Button>
                </div>
              ))}
            </div>
          </section>
        )}
      </div>
    </div>
  );
}

function voucherLabel(voucher: GstErpVoucherRef) {
  return [voucher.voucherType, voucher.voucherNo].filter(Boolean).join(" ") || "Voucher";
}

function voucherCell(value: string | number | null, numeric: boolean) {
  if (value == null || value === "") return "";
  if (numeric && typeof value === "number") return formatMoney(value);
  if (typeof value === "string" && /^\d{4}-\d{2}-\d{2}$/.test(value)) return formatIsoDate(value);
  return String(value);
}

function VoucherDialog({
  vouchers,
  username,
  onClose,
  onErpChanged,
}: {
  vouchers: GstErpVoucherRef[];
  username: string;
  onClose: () => void;
  onErpChanged: () => Promise<void>;
}) {
  const [index, setIndex] = useState(0);
  const voucher = vouchers[Math.min(index, vouchers.length - 1)];
  const detail = useQuery({
    queryKey: ["gst-erp-voucher", voucher.source, voucher.companyName, voucher.voucherType, voucher.voucherNo, voucher.voucherDate, voucher.refNo],
    queryFn: () => getGstErpVoucher(voucher, username),
    staleTime: 10 * 60_000,
  });
  const [action, setAction] = useState<"bill" | "reverse" | null>(null);
  const [newBillNo, setNewBillNo] = useState("");
  const [reversalDate, setReversalDate] = useState(todayIso);
  const [reason, setReason] = useState("");
  const [saving, setSaving] = useState(false);
  const editable = voucher.source === "Journal" && detail.data?.editable === true;

  function selectVoucher(at: number) {
    setIndex(at);
    setAction(null);
  }

  function openAction(next: "bill" | "reverse") {
    setAction(next);
    setNewBillNo(detail.data?.billNo ?? "");
    setReversalDate(todayIso());
    setReason("");
  }

  async function submitAction() {
    if (action === "bill" && !newBillNo.trim()) {
      toast.error("Enter the new bill number.");
      return;
    }
    setSaving(true);
    try {
      const outcome = action === "bill"
        ? await changeGstJournalBillNo(voucher, newBillNo.trim(), reason.trim(), username)
        : await postGstJournalReversal(voucher, reversalDate, reason.trim(), username);
      toast.success(outcome.message);
      setAction(null);
      await Promise.all([detail.refetch(), onErpChanged()]);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "The ERP update failed.");
    } finally {
      setSaving(false);
    }
  }

  return (
    <div className="fixed inset-0 z-[60] flex items-center justify-center bg-black/50 p-4" onClick={onClose}>
      <div
        className="flex max-h-[90vh] w-full max-w-5xl flex-col overflow-hidden rounded-xl border border-border bg-card shadow-2xl"
        onClick={(event) => event.stopPropagation()}
      >
        <div className="flex items-start justify-between gap-3 border-b border-border px-5 py-4">
          <div className="min-w-0">
            <p className="text-xs uppercase tracking-wide text-muted-foreground">ERP voucher · {voucher.companyName}</p>
            <h2 className="mt-1 text-lg font-semibold">{detail.data?.title || voucherLabel(voucher)}</h2>
          </div>
          <button type="button" onClick={onClose} className="rounded-md border border-border p-2 text-muted-foreground hover:text-foreground" aria-label="Close">
            <X className="h-4 w-4" />
          </button>
        </div>
        {vouchers.length > 1 && (
          <div className="flex flex-wrap gap-2 border-b border-border px-5 py-3">
            {vouchers.map((item, at) => (
              <button
                key={`${item.source}-${item.voucherNo}-${item.voucherDate}-${at}`}
                type="button"
                onClick={() => selectVoucher(at)}
                className={cn(
                  "rounded-full border px-3 py-1 text-xs font-medium",
                  at === index ? "border-primary bg-primary/10 text-primary" : "border-border text-muted-foreground hover:text-foreground",
                )}
              >
                {voucherLabel(item)} · {formatIsoDate(item.voucherDate)}
              </button>
            ))}
          </div>
        )}
        <div className="flex-1 space-y-5 overflow-y-auto px-5 py-4">
          {detail.isLoading && (
            <p className="flex items-center gap-2 text-sm text-muted-foreground">
              <Loader2 className="h-4 w-4 animate-spin" /> Loading voucher…
            </p>
          )}
          {detail.isError && <p className="text-sm text-destructive">{detail.error instanceof Error ? detail.error.message : "Could not load the voucher."}</p>}
          {detail.data && (
            <>
              {editable && (
                <div className="space-y-3 rounded-lg border border-amber-500/40 bg-amber-500/5 p-3">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="mr-auto text-sm font-medium">Correct this journal in the ERP</span>
                    <Button size="sm" variant={action === "bill" ? "default" : "outline"} onClick={() => openAction("bill")} disabled={saving}>
                      Change bill no
                    </Button>
                    <Button size="sm" variant={action === "reverse" ? "default" : "outline"} onClick={() => openAction("reverse")} disabled={saving}>
                      Post reversal
                    </Button>
                  </div>
                  {action && (
                    <div className="space-y-3">
                      <p className="text-xs text-muted-foreground">
                        {action === "bill"
                          ? "Updates the bill number on every line of this journal and its bill references. Refused if a payment or adjustment is already against the old bill."
                          : `Posts a new journal with every line of this one swapped Dr ↔ Cr, bill no Rev_${detail.data.billNo ?? ""}. It shows in the ledger summary and cancels this journal in the reconciliation.`}
                      </p>
                      <div className="grid gap-3 sm:grid-cols-2">
                        {action === "bill" ? (
                          <div className="space-y-1.5">
                            <Label>New bill no</Label>
                            <Input value={newBillNo} onChange={(event) => setNewBillNo(event.target.value)} maxLength={100} />
                          </div>
                        ) : (
                          <div className="space-y-1.5">
                            <Label>Reversal date</Label>
                            <DatePickerField value={reversalDate} onChange={setReversalDate} placeholder="Reversal date" />
                          </div>
                        )}
                        <div className="space-y-1.5">
                          <Label>Reason</Label>
                          <Input value={reason} onChange={(event) => setReason(event.target.value)} maxLength={200} placeholder="Optional" />
                        </div>
                      </div>
                      <div className="flex justify-end gap-2">
                        <Button size="sm" variant="ghost" onClick={() => setAction(null)} disabled={saving}>
                          Cancel
                        </Button>
                        <Button size="sm" onClick={submitAction} disabled={saving}>
                          {saving && <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />}
                          {action === "bill" ? "Save to ERP" : "Post reversal to ERP"}
                        </Button>
                      </div>
                    </div>
                  )}
                </div>
              )}
              <dl className="grid grid-cols-1 gap-x-6 gap-y-2 text-sm sm:grid-cols-2 lg:grid-cols-3">
                {detail.data.header.map((field) => (
                  <div key={field.label} className={cn("min-w-0", field.label === "Narration" && "sm:col-span-2 lg:col-span-3")}>
                    <dt className="text-xs text-muted-foreground">{field.label}</dt>
                    <dd className="break-words font-medium">{voucherCell(field.value, typeof field.value === "number")}</dd>
                  </div>
                ))}
              </dl>
              {detail.data.sections
                .filter((section) => section.rows.length > 0)
                .map((section) => (
                  <section key={section.title} className="rounded-lg border border-border">
                    <h3 className="border-b border-border px-3 py-2 text-sm font-semibold">{section.title}</h3>
                    <div className="overflow-x-auto">
                      <table className="w-full text-sm">
                        <thead>
                          <tr className="border-b border-border text-left text-xs uppercase tracking-wide text-muted-foreground">
                            {section.columns.map((column) => (
                              <th key={column.name} className={cn("whitespace-nowrap px-3 py-2", column.numeric && "text-right")}>{column.name}</th>
                            ))}
                          </tr>
                        </thead>
                        <tbody>
                          {section.rows.map((row, rowIndex) => (
                            <tr key={rowIndex} className="border-b border-border/60">
                              {row.map((value, cellIndex) => (
                                <td key={cellIndex} className={cn("px-3 py-2", section.columns[cellIndex]?.numeric ? "whitespace-nowrap text-right tabular-nums" : "min-w-[90px]")}>
                                  {voucherCell(value, section.columns[cellIndex]?.numeric ?? false)}
                                </td>
                              ))}
                            </tr>
                          ))}
                        </tbody>
                        {section.columns.some((column) => column.total) && section.rows.length > 1 && (
                          <tfoot>
                            <tr className="font-semibold">
                              {section.columns.map((column, cellIndex) => (
                                <td key={column.name} className={cn("px-3 py-2", column.numeric && "text-right tabular-nums")}>
                                  {column.total
                                    ? formatMoney(section.rows.reduce((sum, row) => sum + (typeof row[cellIndex] === "number" ? (row[cellIndex] as number) : 0), 0))
                                    : cellIndex === 0 ? "Total" : ""}
                                </td>
                              ))}
                            </tr>
                          </tfoot>
                        )}
                      </table>
                    </div>
                  </section>
                ))}
            </>
          )}
        </div>
      </div>
    </div>
  );
}

function HelpDrawer({ onClose }: { onClose: () => void }) {
  return (
    <div className="fixed inset-0 z-50 flex justify-end bg-black/50" onClick={onClose}>
      <div className="flex h-full w-full max-w-md flex-col border-l border-border bg-card shadow-2xl sm:max-w-lg" onClick={(event) => event.stopPropagation()}>
        <div className="flex items-start justify-between gap-3 border-b border-border px-4 py-4 sm:px-5">
          <div>
            <div className="text-[11px] font-semibold uppercase tracking-wide text-muted-foreground">Guide</div>
            <h2 className="mt-1 text-lg font-semibold tracking-tight">How matching works</h2>
            <p className="mt-1 text-sm text-muted-foreground">ERP purchase bills compared with GSTR-2B. A handled pair keeps the rule on the row.</p>
          </div>
          <button type="button" onClick={onClose} className="inline-flex h-9 w-9 shrink-0 items-center justify-center rounded-lg border border-border text-muted-foreground hover:bg-secondary hover:text-foreground" aria-label="Close">
            <X className="h-4 w-4" />
          </button>
        </div>
        <div className="flex-1 space-y-5 overflow-y-auto px-4 py-4 sm:px-5">
          <section className="space-y-2">
            <h3 className="text-sm font-semibold">1. What we match on</h3>
            <ul className="list-disc space-y-1.5 pl-5 text-sm text-muted-foreground">
              <li><b className="text-foreground">Bill number and supplier GSTIN first.</b> Slashes, dashes, and spaces are ignored.</li>
              <li>The nearest date is used when the taxable value or the GST amount agrees.</li>
              <li>A bill booked in the selected months whose invoice date is in the previous financial year is matched to the stored 2B for that year. Other invoices from those months stay off this list.</li>
              <li>2B filed after the selected range, through October of the next financial year, is also used for matching. An invoice dated in the range that was booked after the range stays Missing in ERP and shows that booking date.</li>
              <li>The supplier GSTIN has to agree. The same short bill number from two suppliers is never paired.</li>
            </ul>
          </section>
          <section className="space-y-2">
            <h3 className="text-sm font-semibold">2. Exceptions that still have a match</h3>
            <ul className="list-disc space-y-1.5 pl-5 text-sm text-muted-foreground">
              <li>
                <b className="text-foreground">Related bill number.</b> The serial is the same after the year and leading zeros are removed, as in ledger reconciliation.{" "}
                <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">SR/059/26-27</code> pairs with{" "}
                <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">59</code>, and{" "}
                <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">G-0007</code> with{" "}
                <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">G-007</code>. A prefix may contain the other prefix, so{" "}
                <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">25-26/AG/166</code> pairs with{" "}
                <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">25-26/G/166</code>. Tax within tolerance is Matched. Tax within 5% stays a potential match.
              </li>
              <li>
                <b className="text-foreground">Asset voucher.</b> An ERP bill numbered{" "}
                <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">CAP 136</code> is the asset voucher. It pairs with the one portal invoice of that supplier that has the same taxable value and the same GST.
              </li>
              <li>
                <b className="text-foreground">Asset voucher, same date.</b> When several CAP bills share one taxable value, a bill is paired only if that date has one open CAP bill and one portal invoice of the same amount and GST.{" "}
                <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">CAP 6</code> on 9 Apr pairs with invoice{" "}
                <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">11</code> on 9 Apr. Two bills on the same day, such as Retailez CAP 67 and CAP 68, stay unmatched.
              </li>
              <li>
                <b className="text-foreground">Same amount, different bill.</b> Same supplier and the same taxable value, and only one open bill on each side. This stays a potential match so it can be reviewed. It is not treated as an ordinary match.
              </li>
              <li>
                <b className="text-foreground">Reversal netted.</b> A journal marked <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">R-</code>, <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">Reversed</code>, <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">Rev.</code>, or <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">_rev</code> (also <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">Rev_</code>, <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">(REV)</code>, <code className="rounded bg-secondary px-1 py-0.5 text-[11px]">Dup Reverse</code>) is added to the original bill with the same number and GSTIN, on the same date or else the nearest one. An unmarked journal that is the exact opposite of a bill from the same supplier, with the same bill date or a related number, is treated the same way. Reversals booked after the selected dates are included when the bill is in range. If the GST cancels, both rows are left off the list. If a balance remains, that balance is matched to 2B. A journal that only repeats a bill already matched, either the opposite amount that day or the same number with a short prefix, is also left off the list.
              </li>
              <li>
                <b className="text-foreground">Reversal of an earlier bill.</b> A reversal whose original bill is outside the selected dates. It is never paired with the original bill in 2B and stays missing in 2B.
              </li>
            </ul>
          </section>
          <section className="space-y-2">
            <h3 className="text-sm font-semibold">3. Status meanings</h3>
            <ul className="list-disc space-y-1.5 pl-5 text-sm text-muted-foreground">
              <li><b className="text-foreground">Matched.</b> Bill and GSTIN agree, or a related bill number, asset voucher, or netted reversal agreed on tax.</li>
              <li><b className="text-foreground">Date differs.</b> The row is matched and the portal date is not the ERP bill date. Filter these from the overview.</li>
              <li><b className="text-foreground">Potential match.</b> The GST amount agrees while taxable differs, the related bill is within 5%, or the same amount was paired for review.</li>
              <li><b className="text-foreground">Mismatch.</b> The bill number agrees and the taxable value does not.</li>
              <li><b className="text-foreground">Missing in ERP / Missing in 2B.</b> No counterpart was found. Transporter invoices with no ERP bill, and credit notes with no matching note, stay here. If the 2B invoice is dated in the selected range and was booked later, the row shows that booking date.</li>
            </ul>
          </section>
          <section className="space-y-2">
            <h3 className="text-sm font-semibold">4. How a handled row is marked</h3>
            <p className="text-sm text-muted-foreground">
              The status pill stays Matched or Potential match. A second pill names the rule. A reviewed potential match keeps Matched or Mismatch and adds Matched after review or Mismatch after review, with the saved reason. The bill sheet shows the ERP number and the 2B number on the same row, and the Excel export has “How matched”, “Review”, and “Review reason” columns.
            </p>
          </section>
        </div>
      </div>
    </div>
  );
}
