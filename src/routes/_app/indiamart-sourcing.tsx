import { useEffect, useMemo, useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import {
  CheckCircle2,
  ClipboardCopy,
  ExternalLink,
  Loader2,
  Plus,
  Search,
  Send,
  Trash2,
} from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/lib/auth-context";
import { canAccessIndiaMartSourcing } from "@/lib/feature-flags";
import { cn } from "@/lib/utils";
import {
  buildRfqNotes,
  fetchIndiaMartIndentLines,
  formatAssistJobBlock,
  formatAssistPack,
  getIndiaMartBatchStatus,
  INDIA_MART_BUYER_POST_URL,
  mapErpUnitToIndiaMart,
  searchIndiaMartIndents,
  startIndiaMartBatch,
  submitIndiaMartOtp,
  suggestProductName,
  type IndiaMartBatchStatus,
  type IndiaMartBuyerProfile,
  type IndiaMartIndentLineRow,
  type IndiaMartIndentSearchRow,
  type QueuedRfqJob,
} from "@/lib/indiamart-sourcing-api";

export const Route = createFileRoute("/_app/indiamart-sourcing")({
  head: () => ({ meta: [{ title: "IndiaMART Sourcing — PO Portal" }] }),
  component: IndiaMartSourcingPage,
});

const MAX_JOBS = 4;
const BUYER_STORAGE_KEY = "indiamart-sourcing-buyer-v1";

type PostMode = "manual" | "server";

type DraftJob = QueuedRfqJob & { key: string };

function jobKey(line: IndiaMartIndentLineRow) {
  return `${line.indentNo}|${line.indentSubCode}`;
}

async function copyText(text: string, label: string) {
  try {
    await navigator.clipboard.writeText(text);
    toast.success(`Copied ${label}`);
  } catch {
    toast.error("Copy failed — select the text and copy manually");
  }
}

function IndiaMartSourcingPage() {
  const { user } = useAuth();
  const allowed = canAccessIndiaMartSourcing(user?.username);

  const [postMode, setPostMode] = useState<PostMode>("manual");
  const [search, setSearch] = useState("");
  const [searching, setSearching] = useState(false);
  const [indents, setIndents] = useState<IndiaMartIndentSearchRow[]>([]);
  const [expandedIndent, setExpandedIndent] = useState<string | null>(null);
  const [linesByIndent, setLinesByIndent] = useState<Record<string, IndiaMartIndentLineRow[]>>({});
  const [linesLoading, setLinesLoading] = useState<string | null>(null);

  const [queue, setQueue] = useState<DraftJob[]>([]);
  const [buyerName, setBuyerName] = useState("");
  const [mobile, setMobile] = useState("");
  const [city, setCity] = useState("Ahmedabad");
  const [companyName, setCompanyName] = useState("");

  const [manualDone, setManualDone] = useState<Record<string, boolean>>({});
  const [activeManualJob, setActiveManualJob] = useState(0);

  const [batch, setBatch] = useState<IndiaMartBatchStatus | null>(null);
  const [otp, setOtp] = useState("");
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    try {
      const raw = localStorage.getItem(BUYER_STORAGE_KEY);
      if (!raw) return;
      const saved = JSON.parse(raw) as Partial<IndiaMartBuyerProfile>;
      if (saved.buyerName) setBuyerName(saved.buyerName);
      if (saved.mobile) setMobile(saved.mobile);
      if (saved.city) setCity(saved.city);
      if (saved.companyName) setCompanyName(saved.companyName);
    } catch {
      /* ignore */
    }
  }, []);

  useEffect(() => {
    const profile: IndiaMartBuyerProfile = { buyerName, mobile, city, companyName };
    try {
      localStorage.setItem(BUYER_STORAGE_KEY, JSON.stringify(profile));
    } catch {
      /* ignore */
    }
  }, [buyerName, mobile, city, companyName]);

  useEffect(() => {
    if (postMode !== "server" || !batch?.batchId) return;
    if (!["processing", "partial", "complete", "error"].includes(batch.status)) return;

    const id = window.setInterval(() => {
      void getIndiaMartBatchStatus(batch.batchId, user?.username ?? "")
        .then(setBatch)
        .catch(() => undefined);
    }, 2500);

    return () => window.clearInterval(id);
  }, [batch?.batchId, batch?.status, postMode, user?.username]);

  const queueKeys = useMemo(() => new Set(queue.map((j) => j.key)), [queue]);

  const buyerProfile = useMemo(
    (): IndiaMartBuyerProfile => ({ buyerName, mobile, city, companyName }),
    [buyerName, mobile, city, companyName],
  );

  const manualProgress = useMemo(() => {
    const done = queue.filter((j) => manualDone[j.key]).length;
    return { done, total: queue.length };
  }, [queue, manualDone]);

  async function runSearch() {
    setSearching(true);
    try {
      const rows = await searchIndiaMartIndents(search.trim());
      setIndents(rows);
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Search failed");
    } finally {
      setSearching(false);
    }
  }

  async function loadLines(indentNo: string) {
    if (linesByIndent[indentNo]) {
      setExpandedIndent(expandedIndent === indentNo ? null : indentNo);
      return;
    }
    setLinesLoading(indentNo);
    try {
      const lines = await fetchIndiaMartIndentLines(indentNo);
      setLinesByIndent((prev) => ({ ...prev, [indentNo]: lines }));
      setExpandedIndent(indentNo);
      if (!companyName && lines[0]?.companyName) setCompanyName(lines[0].companyName ?? "");
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Could not load indent lines");
    } finally {
      setLinesLoading(null);
    }
  }

  function addLine(line: IndiaMartIndentLineRow) {
    const key = jobKey(line);
    if (queueKeys.has(key)) {
      toast.message("This line is already in the queue");
      return;
    }
    if (queue.length >= MAX_JOBS) {
      toast.error(`At most ${MAX_JOBS} inquiries per batch`);
      return;
    }
    const job: DraftJob = {
      key,
      indentNo: line.indentNo,
      indentSubCode: line.indentSubCode,
      productName: suggestProductName(line.itemDesc),
      quantity: line.qty,
      quantityUnit: mapErpUnitToIndiaMart(line.unit),
      specificationNotes: line.purpose ?? undefined,
    };
    setQueue((q) => [...q, job]);
  }

  function updateJob(key: string, patch: Partial<DraftJob>) {
    setQueue((jobs) => jobs.map((j) => (j.key === key ? { ...j, ...patch } : j)));
  }

  function removeJob(key: string) {
    setQueue((jobs) => jobs.filter((j) => j.key !== key));
    setManualDone((prev) => {
      const next = { ...prev };
      delete next[key];
      return next;
    });
  }

  async function startBatch() {
    if (!user?.username) return;
    if (queue.length === 0) {
      toast.error("Add at least one indent line to the queue");
      return;
    }
    setBusy(true);
    setBatch(null);
    try {
      const status = await startIndiaMartBatch({
        username: user.username,
        buyerName,
        mobile,
        city,
        companyName,
        jobs: queue.map(({ key: _k, ...rest }) => rest),
      });
      setBatch(status);
      if (status.needsOtp) toast.message("OTP sent — enter it below");
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Could not start batch");
    } finally {
      setBusy(false);
    }
  }

  async function sendOtp() {
    if (!user?.username || !batch?.batchId) return;
    setBusy(true);
    try {
      const status = await submitIndiaMartOtp(batch.batchId, otp, user.username);
      setBatch(status);
      setOtp("");
      toast.success("Posting requirements on IndiaMART…");
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "OTP failed");
    } finally {
      setBusy(false);
    }
  }

  function openIndiaMart() {
    window.open(INDIA_MART_BUYER_POST_URL, "_blank", "noopener,noreferrer");
  }

  if (!allowed) {
    return (
      <div className="mx-auto max-w-lg p-8 text-center text-sm text-muted-foreground">
        IndiaMART sourcing is not enabled for your login.
      </div>
    );
  }

  const activeJob = queue[activeManualJob];

  return (
    <div className="mx-auto max-w-5xl space-y-6 p-4 pb-16 md:p-6">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <div>
          <h1 className="text-xl font-semibold tracking-tight">IndiaMART sourcing</h1>
          <p className="mt-1 max-w-2xl text-sm text-muted-foreground">
            Pick up to {MAX_JOBS} indent lines. <strong>Manual mode</strong> works on any PC — you post on
            IndiaMART in your own browser.             <strong>Server auto</strong> posts via Playwright on the API machine (one RFQ after another in the
            same session — never in parallel). OTP only here; for debugging, queue one line first, then add
            more once line 1 succeeds.
          </p>
        </div>
        <div className="flex shrink-0 rounded-lg border border-border p-0.5 text-sm">
          <button
            type="button"
            className={cn(
              "rounded-md px-3 py-1.5 font-medium transition-colors",
              postMode === "manual" && "bg-primary text-primary-foreground",
            )}
            onClick={() => setPostMode("manual")}
          >
            Manual
          </button>
          <button
            type="button"
            className={cn(
              "rounded-md px-3 py-1.5 font-medium transition-colors",
              postMode === "server" && "bg-primary text-primary-foreground",
            )}
            onClick={() => setPostMode("server")}
          >
            Server auto
          </button>
        </div>
      </div>

      <div className="grid gap-6 lg:grid-cols-2">
        <section className="space-y-3 rounded-xl border border-border bg-card p-4 shadow-sm">
          <h2 className="text-sm font-semibold">Find indents</h2>
          <div className="flex gap-2">
            <Input
              placeholder="Indent no, item, company…"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              onKeyDown={(e) => e.key === "Enter" && void runSearch()}
            />
            <Button type="button" variant="secondary" disabled={searching} onClick={() => void runSearch()}>
              {searching ? <Loader2 className="h-4 w-4 animate-spin" /> : <Search className="h-4 w-4" />}
            </Button>
          </div>
          <ul className="max-h-80 space-y-1 overflow-y-auto text-sm">
            {indents.map((row) => (
              <li key={row.indentNo} className="rounded-md border border-border/60">
                <button
                  type="button"
                  className="flex w-full items-center justify-between gap-2 px-3 py-2 text-left hover:bg-secondary/40"
                  onClick={() => void loadLines(row.indentNo)}
                >
                  <span className="font-medium">{row.indentNo}</span>
                  <span className="text-xs text-muted-foreground">
                    {row.companyName ?? "—"} · {row.lineCount} line{row.lineCount === 1 ? "" : "s"}
                  </span>
                  {linesLoading === row.indentNo && <Loader2 className="h-3 w-3 animate-spin" />}
                </button>
                {expandedIndent === row.indentNo && linesByIndent[row.indentNo] && (
                  <ul className="border-t border-border/60 bg-secondary/20">
                    {linesByIndent[row.indentNo].map((line) => {
                      const key = jobKey(line);
                      const inQueue = queueKeys.has(key);
                      return (
                        <li
                          key={key}
                          className="flex flex-col gap-1 border-b border-border/40 px-3 py-2 last:border-0 sm:flex-row sm:items-center sm:justify-between"
                        >
                          <div className="min-w-0">
                            <div className="truncate text-xs text-muted-foreground">
                              {line.indentSubCode} · {line.itemCode}
                            </div>
                            <div className="text-sm">{line.itemDesc}</div>
                            <div className="text-xs">
                              {line.qty} {line.unit}
                            </div>
                          </div>
                          <Button
                            type="button"
                            size="sm"
                            variant={inQueue ? "secondary" : "outline"}
                            disabled={inQueue || queue.length >= MAX_JOBS}
                            onClick={() => addLine(line)}
                          >
                            <Plus className="mr-1 h-3 w-3" />
                            {inQueue ? "Queued" : "Add"}
                          </Button>
                        </li>
                      );
                    })}
                  </ul>
                )}
              </li>
            ))}
            {indents.length === 0 && (
              <li className="py-6 text-center text-muted-foreground">Search to list recent indents.</li>
            )}
          </ul>
        </section>

        <section className="space-y-4 rounded-xl border border-border bg-card p-4 shadow-sm">
          <h2 className="text-sm font-semibold">Inquiry queue ({queue.length}/{MAX_JOBS})</h2>
          {queue.length === 0 && (
            <p className="text-sm text-muted-foreground">Add lines from the left. Each line is one IndiaMART RFQ.</p>
          )}
          <ul className="space-y-3">
            {queue.map((job, idx) => (
              <li
                key={job.key}
                className={cn(
                  "rounded-lg border border-border/70 p-3",
                  postMode === "manual" && idx === activeManualJob && "ring-2 ring-primary/40",
                  manualDone[job.key] && "border-emerald-500/40 bg-emerald-500/5",
                )}
              >
                <div className="mb-2 flex items-start justify-between gap-2">
                  <button
                    type="button"
                    className="text-left"
                    onClick={() => postMode === "manual" && setActiveManualJob(idx)}
                  >
                    <div className="text-xs text-muted-foreground">{job.indentSubCode}</div>
                    <div className="text-sm font-medium">{job.indentNo}</div>
                    {manualDone[job.key] && (
                      <span className="text-xs text-emerald-600 dark:text-emerald-400">Posted</span>
                    )}
                  </button>
                  <Button type="button" size="icon" variant="ghost" onClick={() => removeJob(job.key)}>
                    <Trash2 className="h-4 w-4" />
                  </Button>
                </div>
                <div className="grid gap-2 sm:grid-cols-2">
                  <div className="space-y-1 sm:col-span-2">
                    <Label className="text-xs">Product on IndiaMART</Label>
                    <Input
                      value={job.productName}
                      onChange={(e) => updateJob(job.key, { productName: e.target.value })}
                    />
                  </div>
                  <div className="space-y-1">
                    <Label className="text-xs">Quantity</Label>
                    <Input
                      type="number"
                      min={0}
                      value={job.quantity}
                      onChange={(e) => updateJob(job.key, { quantity: Number(e.target.value) })}
                    />
                  </div>
                  <div className="space-y-1">
                    <Label className="text-xs">Unit (meter, Piece, Roll…)</Label>
                    <Input
                      value={job.quantityUnit}
                      onChange={(e) => updateJob(job.key, { quantityUnit: e.target.value })}
                    />
                  </div>
                </div>
              </li>
            ))}
          </ul>

          <div className="grid gap-3 border-t border-border pt-4 sm:grid-cols-2">
            <div className="space-y-1">
              <Label>Your name</Label>
              <Input value={buyerName} onChange={(e) => setBuyerName(e.target.value)} />
            </div>
            <div className="space-y-1">
              <Label>Mobile (OTP on IndiaMART)</Label>
              <Input value={mobile} onChange={(e) => setMobile(e.target.value)} inputMode="tel" />
            </div>
            <div className="space-y-1">
              <Label>City</Label>
              <Input value={city} onChange={(e) => setCity(e.target.value)} />
            </div>
            <div className="space-y-1">
              <Label>Company</Label>
              <Input value={companyName} onChange={(e) => setCompanyName(e.target.value)} />
            </div>
          </div>

          {postMode === "manual" ? (
            <div className="space-y-3 border-t border-border pt-4">
              <div className="flex flex-wrap gap-2">
                <Button type="button" variant="default" disabled={queue.length === 0} onClick={openIndiaMart}>
                  <ExternalLink className="mr-2 h-4 w-4" />
                  Open IndiaMART
                </Button>
                <Button
                  type="button"
                  variant="secondary"
                  disabled={queue.length === 0}
                  onClick={() => void copyText(formatAssistPack(queue, buyerProfile), "all requirements")}
                >
                  <ClipboardCopy className="mr-2 h-4 w-4" />
                  Copy all
                </Button>
              </div>
              {queue.length > 0 && (
                <p className="text-xs text-muted-foreground">
                  Progress: {manualProgress.done}/{manualProgress.total} marked posted
                </p>
              )}
            </div>
          ) : (
            <Button type="button" className="w-full" disabled={busy || queue.length === 0} onClick={() => void startBatch()}>
              {busy ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Send className="mr-2 h-4 w-4" />}
              Send via API (server browser)
            </Button>
          )}
        </section>
      </div>

      {postMode === "manual" && activeJob && (
        <section className="rounded-xl border border-border bg-card p-4 shadow-sm">
          <h2 className="text-sm font-semibold">
            Post requirement {activeManualJob + 1} of {queue.length}
          </h2>
          <ol className="mt-3 list-decimal space-y-2 pl-5 text-sm text-muted-foreground">
            <li>Click <strong>Open IndiaMART</strong> and sign in with your mobile OTP.</li>
            <li>Paste the <strong>product name</strong> into &quot;Enter Product/Service name&quot;.</li>
            <li>
              On the form: quantity <strong>{activeJob.quantity}</strong>, unit{" "}
              <strong>{activeJob.quantityUnit}</strong>, city <strong>{city || "—"}</strong>.
            </li>
            <li>Paste <strong>notes</strong> on the last step, then tap <strong>Get Quotes</strong>.</li>
            <li>After IndiaMART shows &quot;Requirement received&quot;, mark this line posted below.</li>
          </ol>
          <div className="mt-4 grid gap-3 sm:grid-cols-2">
            <div className="space-y-1">
              <Label className="text-xs">Product name</Label>
              <div className="flex gap-2">
                <Input readOnly value={activeJob.productName} className="bg-muted/40" />
                <Button
                  type="button"
                  variant="outline"
                  size="icon"
                  onClick={() => void copyText(activeJob.productName, "product name")}
                >
                  <ClipboardCopy className="h-4 w-4" />
                </Button>
              </div>
            </div>
            <div className="space-y-1">
              <Label className="text-xs">Quantity + unit</Label>
              <div className="flex gap-2">
                <Input
                  readOnly
                  value={`${activeJob.quantity} ${activeJob.quantityUnit}`}
                  className="bg-muted/40"
                />
                <Button
                  type="button"
                  variant="outline"
                  size="icon"
                  onClick={() =>
                    void copyText(`${activeJob.quantity} ${activeJob.quantityUnit}`, "quantity")
                  }
                >
                  <ClipboardCopy className="h-4 w-4" />
                </Button>
              </div>
            </div>
            <div className="space-y-1 sm:col-span-2">
              <Label className="text-xs">Notes (delivery step)</Label>
              <div className="flex gap-2">
                <textarea
                  readOnly
                  rows={3}
                  className="flex-1 rounded-md border border-input bg-muted/40 px-3 py-2 text-sm"
                  value={buildRfqNotes(activeJob, buyerProfile)}
                />
                <Button
                  type="button"
                  variant="outline"
                  size="icon"
                  className="shrink-0 self-start"
                  onClick={() => void copyText(buildRfqNotes(activeJob, buyerProfile), "notes")}
                >
                  <ClipboardCopy className="h-4 w-4" />
                </Button>
              </div>
            </div>
          </div>
          <h3 className="mt-4 text-xs font-medium uppercase tracking-wide text-muted-foreground">Full block</h3>
          <pre className="mt-1 max-h-40 overflow-auto rounded-md border border-border bg-muted/30 p-3 text-xs whitespace-pre-wrap">
            {formatAssistJobBlock(activeJob, buyerProfile, activeManualJob)}
          </pre>
          <div className="mt-4 flex flex-wrap gap-2">
            <Button
              type="button"
              variant="secondary"
              onClick={() => void copyText(formatAssistJobBlock(activeJob, buyerProfile, activeManualJob), "requirement block")}
            >
              <ClipboardCopy className="mr-2 h-4 w-4" />
              Copy block
            </Button>
            <Button
              type="button"
              onClick={() => {
                setManualDone((p) => ({ ...p, [activeJob.key]: true }));
                if (activeManualJob < queue.length - 1) setActiveManualJob((i) => i + 1);
                toast.success("Marked as posted on IndiaMART");
              }}
            >
              <CheckCircle2 className="mr-2 h-4 w-4" />
              Mark posted &amp; next
            </Button>
            {activeManualJob > 0 && (
              <Button type="button" variant="ghost" onClick={() => setActiveManualJob((i) => i - 1)}>
                Previous
              </Button>
            )}
            {activeManualJob < queue.length - 1 && (
              <Button type="button" variant="ghost" onClick={() => setActiveManualJob((i) => i + 1)}>
                Skip to next
              </Button>
            )}
          </div>
        </section>
      )}

      {postMode === "manual" && manualProgress.total > 0 && manualProgress.done === manualProgress.total && (
        <p className="flex items-center gap-2 text-sm text-emerald-700 dark:text-emerald-300">
          <CheckCircle2 className="h-4 w-4" />
          All {manualProgress.total} requirements marked posted. Check IndiaMART Messages for replies.
        </p>
      )}

      {postMode === "server" && batch && (
        <section className="rounded-xl border border-primary/30 bg-card p-4 shadow-sm">
          <h2 className="text-sm font-semibold">Batch status (server)</h2>
          <p className="mt-1 text-sm text-muted-foreground">{batch.message}</p>
          {batch.needsOtp && (
            <div className="mt-4 flex flex-col gap-2 sm:flex-row sm:items-end">
              <div className="flex-1 space-y-1">
                <Label htmlFor="im-otp">OTP</Label>
                <Input
                  id="im-otp"
                  value={otp}
                  onChange={(e) => setOtp(e.target.value)}
                  inputMode="numeric"
                  maxLength={6}
                  placeholder="4-digit OTP"
                />
              </div>
              <Button type="button" disabled={busy || otp.trim().length < 4} onClick={() => void sendOtp()}>
                Verify &amp; post
              </Button>
            </div>
          )}
          <ul className="mt-4 grid gap-2 sm:grid-cols-2">
            {batch.jobs.map((job) => (
              <li
                key={`${job.indentSubCode}-${job.index}`}
                className={cn(
                  "rounded-lg border px-3 py-2 text-sm",
                  job.status === "submitted" && "border-emerald-500/40 bg-emerald-500/5",
                  job.status === "failed" && "border-rose-500/40 bg-rose-500/5",
                  job.status === "running" && "border-amber-500/40 bg-amber-500/5",
                  job.status === "skipped" && "border-border bg-muted/30 opacity-80",
                )}
              >
                <div className="font-medium">{job.productName}</div>
                <div className="text-xs text-muted-foreground">
                  {job.indentSubCode} · {job.quantity} {job.quantityUnit}
                </div>
                <div className="mt-1 text-xs capitalize">{job.status}</div>
                {job.message && <div className="text-xs text-muted-foreground">{job.message}</div>}
              </li>
            ))}
          </ul>
          {batch.status === "complete" && (
            <p className="mt-3 flex items-center gap-2 text-sm text-emerald-700 dark:text-emerald-300">
              <CheckCircle2 className="h-4 w-4" />
              All inquiries posted. Check IndiaMART Messages for seller replies.
            </p>
          )}
        </section>
      )}
    </div>
  );
}