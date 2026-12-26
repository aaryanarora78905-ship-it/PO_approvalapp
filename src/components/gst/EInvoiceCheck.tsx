import { useEffect, useRef, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { CheckCircle2, Clock, Globe2, Loader2, XCircle } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/lib/auth-context";
import { canFetchEInvoices } from "@/lib/feature-flags";
import {
  getEInvoiceWait,
  startEInvoiceFetch,
  submitEInvoiceStep,
  type EInvoiceCompare,
  type EInvoicePortalStep,
  type EInvoiceRow,
} from "@/lib/gst-api";
import { cn } from "@/lib/utils";

const money = new Intl.NumberFormat("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

const SECTION_LABEL: Record<string, string> = { b2b: "B2B", cdnr: "CDNR", cdnur: "CDNUR", exp: "EXP" };

/** Background for the document number and e-invoice cells: green when matched, red when not. */
export function einvoiceTone(row: EInvoiceRow | null | undefined): string {
  if (!row) return "";
  return row.status === "match"
    ? "bg-emerald-100 text-emerald-900 dark:bg-emerald-950 dark:text-emerald-200"
    : "bg-red-100 text-red-900 dark:bg-red-950 dark:text-red-200";
}

export function EInvoiceCell({ row }: { row: EInvoiceRow | null | undefined }) {
  if (!row) return null;
  const ok = row.status === "match";
  const Icon = ok ? CheckCircle2 : XCircle;
  return (
    <span className="inline-flex items-center gap-1 font-medium">
      <Icon className="h-3.5 w-3.5 shrink-0" aria-hidden />
      {ok ? "Match" : row.reason}
    </span>
  );
}

/** One button: log in to the GST portal with the saved GSTR-2B login, then download and compare. */
export function EInvoiceFetchButton({ gstin, month }: { gstin: string | null; month: string }) {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const [step, setStep] = useState<EInvoicePortalStep | null>(null);
  const [value, setValue] = useState("");
  const [busy, setBusy] = useState(false);
  const username = user?.username ?? "";

  const allowed = canFetchEInvoices(username);

  const wait = useQuery({
    queryKey: ["gstr1-einvoice-wait", gstin, month],
    queryFn: () => getEInvoiceWait(gstin ?? "", `${month}-01`),
    enabled: allowed && !!gstin,
    refetchInterval: (query) => (query.state.data?.state === "waiting" ? 30_000 : false),
    refetchIntervalInBackground: true,
  });
  const waiting = wait.data?.state === "waiting";
  const waitedFor = useRef("");
  const waitKey = `${gstin}|${month}`;
  const waitState = wait.data?.state;
  const waitMessage = wait.data?.message ?? "";
  useEffect(() => {
    if (waitState === "waiting") {
      waitedFor.current = waitKey;
    } else if (waitState && waitedFor.current === waitKey) {
      waitedFor.current = "";
      if (waitState === "ready") {
        toast.success(waitMessage);
        void queryClient.invalidateQueries({ queryKey: ["gstr1-einvoice"] });
      } else if (waitState === "failed") {
        toast.error(waitMessage);
      }
    }
  }, [waitState, waitKey, waitMessage, queryClient]);

  if (!allowed) return null;

  async function run(action: () => Promise<EInvoicePortalStep>) {
    setBusy(true);
    try {
      const next = await action();
      setValue("");
      if (next.status === "complete") {
        setStep(null);
        toast.success(next.message);
        await queryClient.invalidateQueries({ queryKey: ["gstr1-einvoice"] });
      } else if (next.status === "waiting") {
        setStep(null);
        toast.info(next.message, { duration: 12_000 });
        await queryClient.invalidateQueries({ queryKey: ["gstr1-einvoice-wait"] });
      } else {
        setStep(next);
      }
    } catch (error) {
      setStep(null);
      toast.error(error instanceof Error ? error.message : "GST portal request failed.");
    } finally {
      setBusy(false);
    }
  }

  const start = () => {
    if (gstin) void run(() => startEInvoiceFetch(gstin, `${month}-01`, username));
  };
  const submit = () => {
    if (!step || !value.trim() || busy) return;
    void run(() => submitEInvoiceStep(step.status === "otp" ? "otp" : "captcha", step.sessionId, value.trim(), username));
  };

  return (
    <>
      <Button
        type="button"
        variant="outline"
        size="sm"
        className="h-9 gap-1.5"
        disabled={!gstin || busy || waiting}
        title={waiting ? waitMessage : gstin ? "Fetch e-invoices from gst.gov.in and compare" : "Pick one GSTIN or unit first"}
        onClick={start}
      >
        {busy ? (
          <Loader2 className="h-4 w-4 animate-spin" />
        ) : waiting ? (
          <Clock className="h-4 w-4" />
        ) : (
          <Globe2 className="h-4 w-4" />
        )}
        {waiting ? "GST is preparing the file" : "Fetch e-invoices"}
      </Button>
      {(waiting || waitState === "requested") && wait.data?.requestedAtUtc ? (
        <p className="w-full text-xs text-muted-foreground">
          Requested at{" "}
          {new Date(wait.data.requestedAtUtc).toLocaleTimeString("en-IN", { hour: "numeric", minute: "2-digit" })}. {waitMessage}
        </p>
      ) : null}
      {waitState === "failed" ? <p className="w-full text-xs text-destructive">{waitMessage}</p> : null}

      <Dialog open={!!step} onOpenChange={(open) => !open && !busy && setStep(null)}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>
              {step?.status === "otp" ? "Enter GST OTP" : step?.status === "error" ? "Could not fetch e-invoices" : "Enter GST captcha"}
            </DialogTitle>
            <DialogDescription className="break-words">
              {step?.message} {step?.gstin ? `GSTIN ${step.gstin}.` : ""}
            </DialogDescription>
          </DialogHeader>
          {step?.status === "error" ? (
            <Button type="button" onClick={start} disabled={busy}>
              {busy ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : null}
              Try again
            </Button>
          ) : (
            <form
              className="space-y-3"
              onSubmit={(event) => {
                event.preventDefault();
                submit();
              }}
            >
              {step?.status === "captcha" && step.captchaImage ? (
                <img
                  src={step.captchaImage}
                  alt="GST portal captcha"
                  className="h-auto max-h-24 w-auto min-w-40 rounded-md border border-border bg-white"
                />
              ) : null}
              <div className="space-y-1.5">
                <Label htmlFor="einvoice-portal-value">{step?.status === "otp" ? "OTP" : "Captcha"}</Label>
                <Input
                  id="einvoice-portal-value"
                  value={value}
                  onChange={(event) => setValue(event.target.value)}
                  autoComplete="off"
                  autoFocus
                  inputMode="numeric"
                  disabled={busy}
                />
              </div>
              <Button type="submit" className="w-full" disabled={busy || !value.trim()}>
                {busy ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : null}
                {busy ? "Fetching from GST…" : "Continue"}
              </Button>
            </form>
          )}
        </DialogContent>
      </Dialog>
    </>
  );
}

/** Match counts for one tab, and the e-invoices of that section that the ERP does not have. */
export function EInvoiceSummary({ data, section }: { data: EInvoiceCompare | undefined; section: string }) {
  if (!data) return null;
  if (!data.hasFile)
    return (
      <p className="border-b border-border px-4 py-2 text-xs text-muted-foreground">
        E-invoices have not been fetched for this month, so nothing is compared yet.
      </p>
    );
  const s = data.sections.find((x) => x.section === section);
  if (!s) return null;
  const extra = data.notInErp.filter((x) => x.section === section);
  return (
    <div className="space-y-2 border-b border-border px-4 py-2.5 text-xs">
      <div className="flex flex-wrap items-center gap-2">
        <span className="font-semibold">E-invoice check</span>
        <span className="rounded-full bg-emerald-100 px-2 py-0.5 font-medium text-emerald-900">{s.matched} match</span>
        <span className={cn("rounded-full px-2 py-0.5 font-medium", s.different ? "bg-red-100 text-red-900" : "bg-muted")}>
          {s.different} different
        </span>
        <span className={cn("rounded-full px-2 py-0.5 font-medium", s.missing ? "bg-red-100 text-red-900" : "bg-muted")}>
          {s.missing} not in e-invoice
        </span>
        <span className={cn("rounded-full px-2 py-0.5 font-medium", s.notInErp ? "bg-red-100 text-red-900" : "bg-muted")}>
          {s.notInErp} not in ERP
        </span>
        <span className="text-muted-foreground">
          {data.gstin}, all units · up to ₹{data.tolerance} counts as a match
          {data.fetchedAtUtc ? ` · fetched ${new Date(data.fetchedAtUtc).toLocaleString("en-IN")}` : ""}
        </span>
      </div>
      {extra.length > 0 ? (
        <details>
          <summary className="cursor-pointer font-medium text-red-800 dark:text-red-300">
            {SECTION_LABEL[section] ?? section} e-invoices that are not in the ERP ({extra.length})
          </summary>
          <div className="mt-2 max-h-64 overflow-auto rounded-md border border-border">
            <table className="w-full border-collapse">
              <thead className="sticky top-0 bg-background text-left">
                <tr>
                  {["Document", "Date", "GSTIN", "Name", "Taxable", "GST", "Status"].map((h) => (
                    <th key={h} className="whitespace-nowrap border border-border px-2 py-1 font-semibold">
                      {h}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {extra.map((x) => (
                  <tr key={`${x.gstin}|${x.number}`}>
                    <td className="whitespace-nowrap border border-border px-2 py-1">{x.number}</td>
                    <td className="whitespace-nowrap border border-border px-2 py-1">{x.date}</td>
                    <td className="whitespace-nowrap border border-border px-2 py-1">{x.gstin}</td>
                    <td className="border border-border px-2 py-1">{x.name}</td>
                    <td className="whitespace-nowrap border border-border px-2 py-1 text-right tabular-nums">{money.format(x.taxable)}</td>
                    <td className="whitespace-nowrap border border-border px-2 py-1 text-right tabular-nums">{money.format(x.tax)}</td>
                    <td className="border border-border px-2 py-1">{x.status}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </details>
      ) : null}
    </div>
  );
}
