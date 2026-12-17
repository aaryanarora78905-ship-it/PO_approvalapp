import { useEffect, useMemo, useState } from "react";
import { Link } from "@tanstack/react-router";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Loader2, Search } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  getMrn,
  getMrnCompanies,
  getMrnGodowns,
  getMrnRollMaterialSummary,
  listMrnDespatchRolls,
  saveMrnDespatchRolls,
  saveMrnGodowns,
  searchMrns,
  type MrnHeader,
  type MrnLoadMode,
} from "@/lib/mrn-api";

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring";

function formatDate(iso: string | null) {
  if (!iso) return "—";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso.slice(0, 10);
  return d.toLocaleDateString("en-IN", { day: "2-digit", month: "short", year: "numeric" });
}

export function MrnExplorer({
  title,
  description,
  loadMode = "standard",
  saveNote = "Godown save rebooks warehouse stock (MRNGodown_Fixes). Blocked after accounting is posted.",
}: {
  title: string;
  description: string;
  loadMode?: MrnLoadMode;
  saveNote?: string;
}) {
  const [company, setCompany] = useState("");
  const [query, setQuery] = useState("");
  const [page, setPage] = useState(0);
  const [selectedSrNo, setSelectedSrNo] = useState<string | null>(null);
  const [searchNonce, setSearchNonce] = useState(0);

  const companiesQuery = useQuery({
    queryKey: ["mrn-companies"],
    queryFn: getMrnCompanies,
    staleTime: 30 * 60_000,
  });

  const companies = companiesQuery.data ?? [];

  const listQuery = useQuery({
    queryKey: ["mrn-search", company, query, page, searchNonce, loadMode],
    queryFn: ({ signal }) =>
      searchMrns(
        { companyName: company, query: query.trim() || undefined, page, pageSize: 30, loadMode },
        signal,
      ),
    enabled: company.length > 0,
    staleTime: 60_000,
    refetchOnWindowFocus: false,
  });

  const detailQuery = useQuery({
    queryKey: ["mrn-detail", selectedSrNo, loadMode],
    queryFn: ({ signal }) => getMrn(selectedSrNo!, loadMode, signal),
    enabled: !!selectedSrNo,
    staleTime: 5 * 60_000,
    refetchOnWindowFocus: false,
  });

  function onSearch() {
    if (!company.trim()) {
      toast.error("Select a company.");
      return;
    }
    setPage(0);
    setSelectedSrNo(null);
    setSearchNonce((n) => n + 1);
  }

  return (
    <div className="space-y-5">
      <Button type="button" variant="ghost" size="sm" asChild>
        <Link to="/stock/mrn">
          <ArrowLeft className="mr-1 h-4 w-4" />
          MRN hub
        </Link>
      </Button>

      <div>
        <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
        <p className="mt-1 text-sm text-muted-foreground">{description}</p>
      </div>

      <div className="grid gap-4 rounded-xl border border-border bg-card p-4 shadow-sm md:grid-cols-[minmax(14rem,1.2fr)_1fr_auto] md:items-end">
        <div className="space-y-1.5">
          <Label>Company</Label>
          <select className={fieldClass} value={company} onChange={(e) => setCompany(e.target.value)}>
            <option value="">Choose company…</option>
            {companies.map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Search SrNo / party / MR no</Label>
          <Input
            className="bg-background shadow-sm"
            value={query}
            placeholder="Optional filter"
            onChange={(e) => setQuery(e.target.value)}
          />
        </div>
        <Button type="button" onClick={onSearch} disabled={listQuery.isFetching}>
          {listQuery.isFetching ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Search className="mr-2 h-4 w-4" />}
          Search
        </Button>
      </div>

      <div className="grid gap-5 lg:grid-cols-[minmax(16rem,22rem)_1fr]">
        <div className="rounded-xl border border-border bg-card shadow-sm">
          <div className="border-b border-border px-3 py-2 text-sm font-medium">Recent MRNs</div>
          <ul className="max-h-[28rem] divide-y divide-border overflow-y-auto text-sm">
            {listQuery.isFetching && !listQuery.data && (
              <li className="flex items-center gap-2 p-3 text-muted-foreground">
                <Loader2 className="h-4 w-4 animate-spin" /> Loading…
              </li>
            )}
            {(listQuery.data?.rows ?? []).map((row) => (
              <li key={row.srNo}>
                <button
                  type="button"
                  className={`w-full px-3 py-2 text-left hover:bg-muted/50 ${selectedSrNo === row.srNo ? "bg-primary/10" : ""}`}
                  onClick={() => setSelectedSrNo(row.srNo)}
                >
                  <div className="font-mono text-xs font-medium">{row.srNo}</div>
                  <div className="truncate text-muted-foreground">{row.partyName}</div>
                  <div className="mt-0.5 flex justify-between text-xs text-muted-foreground">
                    <span>{formatDate(row.sysDate)}</span>
                    <span>{row.godownName ?? "Store Department"}</span>
                  </div>
                </button>
              </li>
            ))}
            {!listQuery.isFetching && (listQuery.data?.rows.length ?? 0) === 0 && company && (
              <li className="p-3 text-muted-foreground">No rows. Run search.</li>
            )}
          </ul>
          {listQuery.data?.hasMore && (
            <div className="border-t border-border p-2">
              <Button type="button" variant="outline" size="sm" className="w-full" onClick={() => setPage((p) => p + 1)}>
                Load more
              </Button>
            </div>
          )}
        </div>

        <MrnDetailPanel
          loading={detailQuery.isFetching}
          error={detailQuery.error}
          detail={detailQuery.data}
          saveNote={saveNote}
        />
      </div>
    </div>
  );
}

function MrnDetailPanel({
  loading,
  error,
  detail,
  saveNote,
}: {
  loading: boolean;
  error: Error | null;
  detail: MrnHeader | undefined;
  saveNote: string;
}) {
  const queryClient = useQueryClient();
  const [lineGodowns, setLineGodowns] = useState<Record<string, string>>({});
  const [headerGodown, setHeaderGodown] = useState("");
  const [saving, setSaving] = useState(false);
  const [rollItem, setRollItem] = useState("");
  const [rollPicks, setRollPicks] = useState<Set<number>>(new Set());
  const [savingRolls, setSavingRolls] = useState(false);

  useEffect(() => {
    if (!detail) return;
    const map: Record<string, string> = {};
    for (const line of detail.lines) {
      const key = `${line.itemCode}|${line.indentSubCode}`;
      map[key] = line.lineGodown ?? detail.godownName;
    }
    setLineGodowns(map);
    setHeaderGodown(detail.godownName);
    setRollItem("");
    setRollPicks(new Set());
  }, [detail?.srNo, detail?.lines, detail?.godownName]);

  const godownsQuery = useQuery({
    queryKey: ["mrn-godowns", detail?.companyName],
    queryFn: () => getMrnGodowns(detail!.companyName),
    enabled: !!detail?.companyName,
    staleTime: 15 * 60_000,
  });
  const godowns = godownsQuery.data ?? [];

  const rollSummaryQuery = useQuery({
    queryKey: ["mrn-roll-summary", detail?.srNo],
    queryFn: () => getMrnRollMaterialSummary(detail!.srNo),
    enabled: !!detail?.srNo,
    staleTime: 60_000,
  });

  const activeRollLine = rollSummaryQuery.data?.lines.find((l) => l.itemCode === rollItem);
  const despatchRollsQuery = useQuery({
    queryKey: ["mrn-despatch-rolls", detail?.companyName, detail?.billNo, rollItem, activeRollLine?.loomType],
    queryFn: () =>
      listMrnDespatchRolls(detail!.companyName, detail!.billNo, rollItem, activeRollLine!.loomType),
    enabled: !!detail && !!activeRollLine?.isInternalVendor && rollItem.length > 0,
    staleTime: 30_000,
  });

  const lineTotal = useMemo(
    () => (detail?.lines ?? []).reduce((s, l) => s + l.acceptedQty, 0),
    [detail?.lines],
  );

  async function onSaveGodowns() {
    if (!detail || detail.godownLocked) {
      toast.error("Godown cannot be changed on this MRN.");
      return;
    }
    setSaving(true);
    try {
      const result = await saveMrnGodowns(detail.srNo, {
        headerGodownName: headerGodown,
        confirmStockMove: true,
        lines: detail.lines.map((l) => ({
          itemCode: l.itemCode,
          indentSubCode: l.indentSubCode,
          godownName: lineGodowns[`${l.itemCode}|${l.indentSubCode}`] ?? headerGodown,
        })),
      });
      toast.success(result.message);
      await queryClient.invalidateQueries({ queryKey: ["mrn-detail", detail.srNo] });
    } catch (e) {
      toast.error(e instanceof Error ? e.message : "Save failed");
    } finally {
      setSaving(false);
    }
  }

  async function onSaveRolls() {
    if (!detail || !activeRollLine) return;
    const ids = [...rollPicks];
    if (ids.length === 0) {
      toast.error("Tick at least one roll.");
      return;
    }
    setSavingRolls(true);
    try {
      const msg = await saveMrnDespatchRolls(detail.srNo, {
        itemCode: activeRollLine.itemCode,
        loomType: activeRollLine.loomType,
        transIds: ids,
        confirmWrite: true,
      });
      toast.success(msg);
      await rollSummaryQuery.refetch();
      setRollPicks(new Set());
    } catch (e) {
      toast.error(e instanceof Error ? e.message : "Roll save failed");
    } finally {
      setSavingRolls(false);
    }
  }

  if (!detail && !loading) {
    return (
      <div className="flex min-h-[12rem] items-center justify-center rounded-xl border border-dashed border-border bg-muted/20 p-6 text-sm text-muted-foreground">
        Select an MRN from the list.
      </div>
    );
  }

  if (loading && !detail) {
    return (
      <div className="flex min-h-[12rem] items-center justify-center rounded-xl border border-border bg-card p-6">
        <Loader2 className="h-6 w-6 animate-spin text-muted-foreground" />
      </div>
    );
  }

  if (error) return <p className="text-sm text-destructive">{error.message}</p>;
  if (!detail) return null;

  return (
    <div className="space-y-4 rounded-xl border border-border bg-card p-4 shadow-sm">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <p className="font-mono text-lg font-semibold">{detail.srNo}</p>
          <p className="text-sm text-muted-foreground">{detail.partyName}</p>
        </div>
        <div className="space-y-1">
          <Label className="text-xs text-muted-foreground">Header godown</Label>
          <select
            className={fieldClass}
            disabled={detail.godownLocked}
            value={headerGodown}
            onChange={(e) => setHeaderGodown(e.target.value)}
          >
            {godowns.map((g) => (
              <option key={g} value={g}>
                {g}
              </option>
            ))}
          </select>
        </div>
      </div>
      {detail.godownLocked && (
        <p className="text-xs text-amber-700 dark:text-amber-300">Accounting is posted — godown is read-only.</p>
      )}

      <dl className="grid gap-2 text-sm sm:grid-cols-2 lg:grid-cols-3">
        <DtDd label="Date" value={formatDate(detail.sysDate)} />
        <DtDd label="MR no" value={detail.mrNo || "—"} />
        <DtDd label="Bill / challan" value={`${detail.billNo || "—"} / ${detail.challanNo || "—"}`} />
        <DtDd label="Dept" value={detail.deptt || "—"} />
        <DtDd label="Report" value={detail.reportType || "—"} />
        <DtDd label="Accepted qty sum" value={lineTotal.toLocaleString("en-IN", { maximumFractionDigits: 3 })} />
      </dl>

      {detail.remarks && <p className="text-sm text-muted-foreground">{detail.remarks}</p>}

      <div className="overflow-x-auto rounded-lg border border-border">
        <table className="w-full min-w-[640px] border-collapse text-sm">
          <thead>
            <tr className="border-b bg-muted/50 text-left text-xs uppercase tracking-wide text-muted-foreground">
              <th className="p-2">Item</th>
              <th className="p-2">PO</th>
              <th className="p-2">Godown</th>
              <th className="p-2 text-right">Accepted</th>
              <th className="p-2 text-right">Net wt</th>
            </tr>
          </thead>
          <tbody>
            {detail.lines.map((line) => (
              <tr key={`${line.itemCode}-${line.indentSubCode}`} className="border-b border-border/60">
                <td className="p-2">
                  <div className="font-medium">{line.itemCode}</div>
                  <div className="text-xs text-muted-foreground">{line.itemName}</div>
                </td>
                <td className="p-2 font-mono text-xs">{line.poNo}</td>
                <td className="p-2">
                  <select
                    className={fieldClass + " h-8 text-xs"}
                    disabled={detail.godownLocked}
                    value={lineGodowns[`${line.itemCode}|${line.indentSubCode}`] ?? detail.godownName}
                    onChange={(e) =>
                      setLineGodowns((m) => ({ ...m, [`${line.itemCode}|${line.indentSubCode}`]: e.target.value }))
                    }
                  >
                    {godowns.map((g) => (
                      <option key={g} value={g}>
                        {g}
                      </option>
                    ))}
                  </select>
                </td>
                <td className="p-2 text-right tabular-nums">
                  {line.acceptedQty.toLocaleString("en-IN", { maximumFractionDigits: 3 })} {line.unit}
                </td>
                <td className="p-2 text-right tabular-nums">{line.netWt.toLocaleString("en-IN", { maximumFractionDigits: 3 })}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {!detail.godownLocked && (
        <Button type="button" size="sm" disabled={saving} onClick={onSaveGodowns}>
          {saving ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : null}
          Save godowns
        </Button>
      )}

      {(rollSummaryQuery.data?.lines.length ?? 0) > 0 && (
        <div className="space-y-3 rounded-lg border border-border bg-muted/20 p-3">
          <p className="text-sm font-medium">Roll Material</p>
          <select className={fieldClass} value={rollItem} onChange={(e) => setRollItem(e.target.value)}>
            <option value="">Choose fabric line…</option>
            {rollSummaryQuery.data!.lines.map((l) => (
              <option key={l.itemCode} value={l.itemCode}>
                {l.itemCode} — MRN {l.acceptedKg.toFixed(3)} kg / rolls {l.rollKgSaved.toFixed(3)} kg
              </option>
            ))}
          </select>
          {activeRollLine && !activeRollLine.isInternalVendor && (
            <p className="text-xs text-muted-foreground">Third-party roll entry stays in ERP (Excel grid).</p>
          )}
          {activeRollLine?.isInternalVendor && (
            <>
              <div className="overflow-x-auto rounded border border-border bg-card">
                <table className="w-full text-xs">
                  <thead>
                    <tr className="border-b bg-muted/40 text-left">
                      <th className="p-2 w-10" />
                      <th className="p-2">Roll</th>
                      <th className="p-2 text-right">Kg</th>
                    </tr>
                  </thead>
                  <tbody>
                    {(despatchRollsQuery.data ?? []).map((r) => (
                      <tr key={r.transId} className="border-b border-border/50">
                        <td className="p-2">
                          <input
                            type="checkbox"
                            checked={rollPicks.has(r.transId)}
                            onChange={(e) => {
                              setRollPicks((prev) => {
                                const next = new Set(prev);
                                if (e.target.checked) next.add(r.transId);
                                else next.delete(r.transId);
                                return next;
                              });
                            }}
                          />
                        </td>
                        <td className="p-2 font-mono">{r.rollNo}</td>
                        <td className="p-2 text-right tabular-nums">{r.netWt.toFixed(3)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <Button type="button" size="sm" variant="secondary" disabled={savingRolls} onClick={onSaveRolls}>
                {savingRolls ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : null}
                Save internal rolls
              </Button>
            </>
          )}
        </div>
      )}

      <p className="text-xs text-muted-foreground">{saveNote}</p>
    </div>
  );
}

function DtDd({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <dt className="text-muted-foreground">{label}</dt>
      <dd>{value}</dd>
    </div>
  );
}