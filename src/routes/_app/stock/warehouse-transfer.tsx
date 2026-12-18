import { useEffect, useMemo, useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Loader2, Search } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { getMrnCompanies } from "@/lib/mrn-api";
import {
  executeWarehouseTransfer,
  listWarehouseTransferRolls,
  getWarehouseTransferGodowns,
} from "@/lib/warehouse-transfer-api";

export const Route = createFileRoute("/_app/stock/warehouse-transfer")({
  head: () => ({ meta: [{ title: "Roll transfer — PO Portal" }] }),
  component: WarehouseTransferPage,
});

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring";

function monthStartIso() {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-01`;
}

function todayIso() {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

function WarehouseTransferPage() {
  const [company, setCompany] = useState("");
  const [fromGodown, setFromGodown] = useState("");
  const [toGodown, setToGodown] = useState("");
  const [rollType, setRollType] = useState("Loom");
  const [dateFrom, setDateFrom] = useState(monthStartIso);
  const [dateTo, setDateTo] = useState(todayIso);
  const [page, setPage] = useState(0);
  const [filter, setFilter] = useState("");
  const [submitted, setSubmitted] = useState<{
    companyName: string;
    fromGodown: string;
    rollType: string;
    dateFrom: string;
    dateTo: string;
  } | null>(null);
  const [nonce, setNonce] = useState(0);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [transferDate, setTransferDate] = useState(todayIso);
  const [despatchParty, setDespatchParty] = useState("");
  const [despatchPurpose, setDespatchPurpose] = useState("");
  const [despatchType, setDespatchType] = useState("");
  const [posting, setPosting] = useState(false);
  const [allRows, setAllRows] = useState<
    Awaited<ReturnType<typeof listWarehouseTransferRolls>>["rows"]
  >([]);

  const companiesQuery = useQuery({
    queryKey: ["mrn-companies"],
    queryFn: getMrnCompanies,
    staleTime: 30 * 60_000,
  });

  const godownsQuery = useQuery({
    queryKey: ["wh-godowns", company],
    queryFn: () => getWarehouseTransferGodowns(company),
    enabled: company.length > 0,
    staleTime: 15 * 60_000,
  });

  const rollsQuery = useQuery({
    queryKey: ["wh-rolls", submitted, page, nonce],
    queryFn: ({ signal }) =>
      listWarehouseTransferRolls({ ...submitted!, page, pageSize: 50 }, signal),
    enabled: !!submitted,
    staleTime: 60_000,
    refetchOnWindowFocus: false,
  });

  useEffect(() => {
    if (!rollsQuery.data) return;
    if (page === 0) setAllRows(rollsQuery.data.rows);
    else setAllRows((prev) => [...prev, ...rollsQuery.data!.rows]);
  }, [rollsQuery.data, page]);

  const rows = useMemo(() => {
    const list = allRows;
    const q = filter.trim().toLowerCase();
    if (!q) return list;
    return list.filter(
      (r) =>
        r.rollNo.toLowerCase().includes(q) ||
        r.itemCode.toLowerCase().includes(q) ||
        r.quality.toLowerCase().includes(q),
    );
  }, [allRows, filter]);

  function toggleRoll(rollNo: string) {
    setSelected((prev) => {
      const next = new Set(prev);
      if (next.has(rollNo)) next.delete(rollNo);
      else next.add(rollNo);
      return next;
    });
  }

  async function onPost() {
    if (!submitted || !toGodown) {
      toast.error("Load rolls and choose a to godown.");
      return;
    }
    const rollNos = [...selected];
    if (rollNos.length === 0) {
      toast.error("Select at least one roll.");
      return;
    }
    if (!window.confirm(`Post transfer of ${rollNos.length} roll(s) to ${toGodown}?`)) return;
    setPosting(true);
    try {
      const result = await executeWarehouseTransfer({
        companyName: submitted.companyName,
        fromGodown: submitted.fromGodown,
        toGodown,
        rollType: submitted.rollType,
        transferDate,
        rollNos,
        confirmWrite: true,
        despatchPartyName: toGodown === "Despatch Godown" ? despatchParty : undefined,
        despatchPurpose: toGodown === "Despatch Godown" ? despatchPurpose : undefined,
        despatchType: toGodown === "Despatch Godown" ? despatchType : undefined,
      });
      toast.success(result.packingListNo ? `${result.message} Packing: ${result.packingListNo}` : result.message);
      setSelected(new Set());
      setNonce((n) => n + 1);
      setPage(0);
    } catch (e) {
      toast.error(e instanceof Error ? e.message : "Post failed");
    } finally {
      setPosting(false);
    }
  }

  function onLoad() {
    if (!company || !fromGodown) {
      toast.error("Company and from godown are required.");
      return;
    }
    setPage(0);
    setSelected(new Set());
    setAllRows([]);
    setNonce((n) => n + 1);
    setSubmitted({ companyName: company, fromGodown, rollType, dateFrom, dateTo });
  }

  return (
    <div className="space-y-5">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Roll Transfer</h1>
        <p className="mt-1 max-w-3xl text-sm text-muted-foreground">
          FrmWareHouseTransferNew. Search rolls between two dates, tick them, and transfer. A move onto Despatch adds the same kilograms there. The roll card stays. Raw material quantity uses Raw material transfer.
        </p>
      </div>

      <div className="flex gap-3 rounded-lg border border-amber-200/80 bg-amber-50/80 p-3 text-sm text-amber-950 dark:border-amber-900/50 dark:bg-amber-950/30 dark:text-amber-100">
        <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
        <p>
          Posting uses <strong>SP_Prod_RMD_transaction</strong> and the invoice-rule Despatch Godown plus (MRNGodown_Fixes /
          InvoiceRule_SA_Fixes). Confirm before posting — this updates live stock.
        </p>
      </div>

      <div className="grid gap-4 rounded-xl border border-border bg-card p-4 shadow-sm md:grid-cols-2 xl:grid-cols-4">
        <div className="space-y-1.5">
          <Label>Company</Label>
          <select className={fieldClass} value={company} onChange={(e) => setCompany(e.target.value)}>
            <option value="">Choose…</option>
            {(companiesQuery.data ?? []).map((c) => (
              <option key={c} value={c}>
                {c}
              </option>
            ))}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>From godown</Label>
          <select className={fieldClass} value={fromGodown} onChange={(e) => setFromGodown(e.target.value)}>
            <option value="">Choose…</option>
            {(godownsQuery.data ?? []).map((g) => (
              <option key={g} value={g}>
                {g}
              </option>
            ))}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>To godown (planning)</Label>
          <select className={fieldClass} value={toGodown} onChange={(e) => setToGodown(e.target.value)}>
            <option value="">—</option>
            {(godownsQuery.data ?? []).map((g) => (
              <option key={g} value={g}>
                {g}
              </option>
            ))}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Roll type</Label>
          <select className={fieldClass} value={rollType} onChange={(e) => setRollType(e.target.value)}>
            <option value="Loom">Loom</option>
            <option value="Needleloom">Needle Loom</option>
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>From date</Label>
          <Input type="date" className="bg-background" value={dateFrom} onChange={(e) => setDateFrom(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>To date</Label>
          <Input type="date" className="bg-background" value={dateTo} onChange={(e) => setDateTo(e.target.value)} />
        </div>
        <div className="flex items-end md:col-span-2">
          <Button type="button" onClick={onLoad} disabled={rollsQuery.isFetching}>
            {rollsQuery.isFetching ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Search className="mr-2 h-4 w-4" />}
            Load rolls
          </Button>
        </div>
      </div>

      {toGodown === "Despatch Godown" && (
        <div className="grid gap-3 rounded-lg border border-border bg-card p-4 md:grid-cols-3">
          <div className="space-y-1.5">
            <Label>Party (required)</Label>
            <Input className="bg-background" value={despatchParty} onChange={(e) => setDespatchParty(e.target.value)} />
          </div>
          <div className="space-y-1.5">
            <Label>Purpose</Label>
            <Input className="bg-background" value={despatchPurpose} onChange={(e) => setDespatchPurpose(e.target.value)} />
          </div>
          <div className="space-y-1.5">
            <Label>Type</Label>
            <Input className="bg-background" value={despatchType} onChange={(e) => setDespatchType(e.target.value)} />
          </div>
        </div>
      )}

      <div className="flex flex-wrap items-end gap-3">
        <div className="space-y-1.5">
          <Label>Transfer date</Label>
          <Input type="date" className="bg-background" value={transferDate} onChange={(e) => setTransferDate(e.target.value)} />
        </div>
        {submitted && (
          <Button type="button" variant="default" disabled={posting || !toGodown} onClick={onPost}>
            {posting ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : null}
            Post transfer ({selected.size})
          </Button>
        )}
      </div>

      {rollsQuery.data?.note && <p className="text-xs text-muted-foreground">{rollsQuery.data.note}</p>}
      {rollsQuery.isError && (
        <p className="text-sm text-destructive">{rollsQuery.error instanceof Error ? rollsQuery.error.message : "Roll list failed"}</p>
      )}

      {submitted && (
        <div className="space-y-3">
          <Input
            className="max-w-sm bg-background"
            placeholder="Filter loaded rolls…"
            value={filter}
            onChange={(e) => setFilter(e.target.value)}
          />
          <div className="overflow-x-auto rounded-xl border border-border bg-card shadow-sm">
            <table className="w-full min-w-[720px] border-collapse text-sm">
              <thead>
                <tr className="border-b bg-muted/50 text-left text-xs uppercase text-muted-foreground">
                  <th className="p-2 w-10" />
                  <th className="p-2">Roll</th>
                  <th className="p-2">Item</th>
                  <th className="p-2">Quality</th>
                  <th className="p-2 text-right">Kg</th>
                  <th className="p-2 text-right">Metre</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((r) => (
                  <tr key={r.rollNo} className="border-b border-border/60">
                    <td className="p-2">
                      <input
                        type="checkbox"
                        checked={selected.has(r.rollNo)}
                        onChange={() => toggleRoll(r.rollNo)}
                      />
                    </td>
                    <td className="p-2 font-mono text-xs">{r.rollNo}</td>
                    <td className="p-2">
                      <div className="font-medium">{r.itemCode}</div>
                      <div className="text-xs text-muted-foreground">{r.itemName}</div>
                    </td>
                    <td className="p-2">{r.quality}</td>
                    <td className="p-2 text-right tabular-nums">{r.netWt.toFixed(3)}</td>
                    <td className="p-2 text-right tabular-nums">{r.metre.toFixed(1)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {rollsQuery.data?.hasMore && (
            <Button type="button" variant="outline" size="sm" onClick={() => setPage((p) => p + 1)}>
              Load more
            </Button>
          )}
        </div>
      )}
    </div>
  );
}