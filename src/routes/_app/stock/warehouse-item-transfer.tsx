import { useCallback, useEffect, useMemo, useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Loader2, Search } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { getLookups } from "@/lib/domestic-invoice-api";
import { WALK_COMPANY, walkLoadDate } from "@/lib/test-walk";
import { useWalkApply } from "@/lib/test-walk-bus";
import { getMrnCompanies } from "@/lib/mrn-api";
import {
  executeItemWarehouseTransfer,
  getItemWarehouseTransferGodowns,
  listItemWarehouseTransferItems,
  type ItemWarehouseTransferRow,
} from "@/lib/item-warehouse-transfer-api";
import { DesktopOnly, PhoneOnly } from "@/components/phone-entry";
import { isTestApiBase } from "@/lib/api-config";

export const Route = createFileRoute("/_app/stock/warehouse-item-transfer")({
  head: () => ({ meta: [{ title: "Item warehouse transfer — PO Portal" }] }),
  component: ItemWarehouseTransferPage,
});

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring";

const despatchPurposes = ["Sales", "Going for Job Work", "Received for Job Work", "Export"];

function todayIso() {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

type QtyMap = Record<string, string>;

function ItemWarehouseTransferPage() {
  const [company, setCompany] = useState("");
  const [fromGodown, setFromGodown] = useState("");
  const [toGodown, setToGodown] = useState("");
  const [transferDate, setTransferDate] = useState(todayIso);
  const [itemQuery, setItemQuery] = useState("");
  const [page, setPage] = useState(0);
  const [allRows, setAllRows] = useState<ItemWarehouseTransferRow[]>([]);
  const [wantTape, setWantTape] = useState(false);
  const [qty, setQty] = useState<QtyMap>({});
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [submitted, setSubmitted] = useState<{ companyName: string; fromGodown: string } | null>(null);
  const [nonce, setNonce] = useState(0);
  const [posting, setPosting] = useState(false);
  const [despatchParty, setDespatchParty] = useState("");
  const [despatchInv, setDespatchInv] = useState("");
  const [despatchPurpose, setDespatchPurpose] = useState("");
  const [despatchRemarks, setDespatchRemarks] = useState("");

  const buyersQuery = useQuery({
    queryKey: ["item-despatch-buyers", company],
    queryFn: () => getLookups(company, todayIso()),
    enabled: company.length > 0 && toGodown === "Despatch Godown",
    staleTime: 5 * 60_000,
  });

  const companiesQuery = useQuery({
    queryKey: ["mrn-companies"],
    queryFn: getMrnCompanies,
    staleTime: 30 * 60_000,
  });

  const godownsQuery = useQuery({
    queryKey: ["item-wh-godowns", company],
    queryFn: () => getItemWarehouseTransferGodowns(company),
    enabled: company.length > 0,
    staleTime: 15 * 60_000,
  });

  const itemsQuery = useQuery({
    queryKey: ["item-wh-items", submitted, transferDate, itemQuery, page, nonce],
    queryFn: ({ signal }) =>
      listItemWarehouseTransferItems(
        {
          companyName: submitted!.companyName,
          fromGodown: submitted!.fromGodown,
          asOfDate: transferDate,
          onlyPositiveStock: true,
          query: itemQuery.trim() || undefined,
          page,
          pageSize: 80,
        },
        signal,
      ),
    enabled: !!submitted,
    staleTime: 60_000,
    refetchOnWindowFocus: false,
  });

  useEffect(() => {
    if (!itemsQuery.data) return;
    if (page === 0) setAllRows(itemsQuery.data.rows);
    else setAllRows((prev) => [...prev, ...itemsQuery.data!.rows]);
  }, [itemsQuery.data, page]);

  useEffect(() => {
    if (!wantTape || !allRows.some((row) => row.itemCode === "RAW05951")) return;
    setQty((current) => ({ ...current, RAW05951: "7000" }));
    setSelected(new Set(["RAW05951"]));
  }, [allRows, wantTape]);

  useWalkApply([9, 112], useCallback(() => {
    setCompany(WALK_COMPANY);
    setFromGodown("Bobbin Godown");
    setToGodown("Loom Godown");
    setTransferDate(walkLoadDate());
    setWantTape(true);
    setPage(0);
    setSubmitted({ companyName: WALK_COMPANY, fromGodown: "Bobbin Godown" });
  }, []));

  const postLines = useMemo(() => {
    return [...selected]
      .map((code) => ({
        itemCode: code,
        qty: Number(qty[code] ?? 0),
      }))
      .filter((l) => l.qty > 0);
  }, [selected, qty]);

  function onLoad() {
    if (!company || !fromGodown) {
      toast.error("Company and from godown are required.");
      return;
    }
    setPage(0);
    setAllRows([]);
    setSelected(new Set());
    setQty({});
    setNonce((n) => n + 1);
    setSubmitted({ companyName: company, fromGodown });
  }

  function toggleRow(row: ItemWarehouseTransferRow) {
    if (row.transferBlocked) {
      toast.error(`${row.itemCode} uses roll transfer, not item transfer.`);
      return;
    }
    setSelected((prev) => {
      const next = new Set(prev);
      if (next.has(row.itemCode)) next.delete(row.itemCode);
      else next.add(row.itemCode);
      return next;
    });
    if (!qty[row.itemCode]) {
      setQty((m) => ({ ...m, [row.itemCode]: String(row.stockInHand) }));
    }
  }

  async function onPost() {
    if (!submitted || !toGodown) {
      toast.error("Load items and choose to godown.");
      return;
    }
    if (postLines.length === 0) {
      toast.error("Select items and enter transfer qty.");
      return;
    }
    if (!window.confirm(`Post ${postLines.length} item line(s) to ${toGodown}?`)) return;
    setPosting(true);
    try {
      const result = await executeItemWarehouseTransfer({
        companyName: submitted.companyName,
        fromGodown: submitted.fromGodown,
        toGodown,
        transferDate,
        lines: postLines,
        confirmWrite: true,
        despatchPartyName: toGodown === "Despatch Godown" ? despatchParty : undefined,
        despatchInvNo: toGodown === "Despatch Godown" ? despatchInv : undefined,
        despatchPurpose: toGodown === "Despatch Godown" ? despatchPurpose : undefined,
        despatchRemarks: toGodown === "Despatch Godown" ? despatchRemarks : undefined,
      });
      toast.success(result.packingListNo ? `${result.message} Packing: ${result.packingListNo}` : result.message);
      setSelected(new Set());
      setQty({});
      setToGodown("");
      setItemQuery("");
      setDespatchParty("");
      setDespatchInv("");
      setDespatchPurpose("");
      setDespatchRemarks("");
      setNonce((n) => n + 1);
      setPage(0);
    } catch (e) {
      toast.error(e instanceof Error ? e.message : "Post failed");
    } finally {
      setPosting(false);
    }
  }

  return (
    <div className="space-y-5">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Raw Material Transfer</h1>
        <p className="phone-hide-help mt-1 max-w-3xl text-sm text-muted-foreground">
          Same path as ERP <strong>frmWareHousetoWareHouseTransfer_New1</strong> (invoice-rule copy):{" "}
          <code className="text-xs">WarehousetoWareHouse</code>, warehouse stock, Despatch plus until invoice, tape packing.
          Fabric WIP rolls use <strong>Roll transfer</strong> instead.
        </p>
      </div>

      <div className="flex gap-3 rounded-lg border border-amber-200/80 bg-amber-50/80 p-3 text-sm text-amber-950 dark:border-amber-900/50 dark:bg-amber-950/30 dark:text-amber-100">
        <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
        <p>Live posting — confirm before save. Yarn despatch dialog and Inhouse Liner Bag history remain ERP-only for now.</p>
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
          <Label>To godown</Label>
          <select className={fieldClass} value={toGodown} onChange={(e) => setToGodown(e.target.value)}>
            <option value="">Choose…</option>
            {(godownsQuery.data ?? []).map((g) => (
              <option key={g} value={g}>
                {g}
              </option>
            ))}
          </select>
        </div>
        {isTestApiBase() && fromGodown === "Bobbin Godown" && toGodown === "Loom Godown" ? (
          <p className="text-sm text-muted-foreground md:col-span-2">
            Tape moved to Loom Godown becomes Loom WIP. Loom and needle consume Loom WIP.
          </p>
        ) : null}
        <div className="space-y-1.5">
          <Label>Transfer date</Label>
          <Input type="date" className="bg-background" value={transferDate} onChange={(e) => setTransferDate(e.target.value)} />
        </div>
        <div className="flex items-end md:col-span-2">
          <Button type="button" onClick={onLoad} disabled={itemsQuery.isFetching}>
            {itemsQuery.isFetching ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Search className="mr-2 h-4 w-4" />}
            Load items
          </Button>
        </div>
      </div>

      {toGodown === "Despatch Godown" && (
        <div className="grid gap-3 rounded-lg border border-border bg-card p-4 md:grid-cols-2">
          <div className="space-y-1.5">
            <Label>Party</Label>
            <select className={fieldClass} value={despatchParty} onChange={(e) => setDespatchParty(e.target.value)}>
              <option value="">Select party</option>
              {(buyersQuery.data?.buyers ?? []).map((name) => (
                <option key={name} value={name}>{name}</option>
              ))}
            </select>
          </div>
          <div className="space-y-1.5">
            <Label>Invoice no</Label>
            <Input className="bg-background" value={despatchInv} onChange={(e) => setDespatchInv(e.target.value)} />
          </div>
          <div className="space-y-1.5">
            <Label>Purpose</Label>
            <select className={fieldClass} value={despatchPurpose} onChange={(e) => setDespatchPurpose(e.target.value)}>
              <option value="">Select purpose</option>
              {despatchPurposes.map((name) => (
                <option key={name} value={name}>{name}</option>
              ))}
            </select>
          </div>
          <div className="space-y-1.5">
            <Label>Remarks</Label>
            <Input className="bg-background" value={despatchRemarks} onChange={(e) => setDespatchRemarks(e.target.value)} />
          </div>
        </div>
      )}

      {submitted && (
        <div className="space-y-3">
          <div className="flex flex-wrap items-center gap-3">
            <Input
              className="max-w-sm bg-background"
              placeholder="Filter item code / name…"
              value={itemQuery}
              onChange={(e) => {
                setItemQuery(e.target.value);
                setPage(0);
                setNonce((n) => n + 1);
              }}
            />
            <Button type="button" disabled={posting || !toGodown} onClick={onPost}>
              {posting ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : null}
              Post transfer ({postLines.length})
            </Button>
          </div>
          <PhoneOnly className="space-y-2">
            {allRows.map((r) => (
              <div key={r.itemCode} className="rounded-xl border border-border bg-card px-3 py-3">
                <label className="flex items-start gap-3">
                  <input
                    type="checkbox"
                    className="mt-1 h-5 w-5"
                    disabled={r.transferBlocked}
                    checked={selected.has(r.itemCode)}
                    onChange={() => toggleRow(r)}
                  />
                  <span className="min-w-0 flex-1">
                    <span className="block text-sm font-medium">{r.itemName || r.itemCode}</span>
                    <span className="block font-mono text-xs text-muted-foreground">{r.itemCode}</span>
                    {r.transferBlocked && <span className="text-xs text-amber-600">Use roll transfer</span>}
                  </span>
                  <span className="text-right text-sm tabular-nums">{r.stockInHand.toFixed(2)}</span>
                </label>
                <Input
                  className="mt-2 h-10 bg-background text-right tabular-nums"
                  type="number"
                  min={0}
                  step="0.01"
                  disabled={!selected.has(r.itemCode)}
                  value={qty[r.itemCode] ?? ""}
                  onChange={(e) => setQty((m) => ({ ...m, [r.itemCode]: e.target.value }))}
                  placeholder="Transfer qty"
                />
              </div>
            ))}
          </PhoneOnly>
          <DesktopOnly>
          <div className="overflow-x-auto rounded-xl border border-border bg-card shadow-sm">
            <table className="w-full min-w-[720px] border-collapse text-sm">
              <thead>
                <tr className="border-b bg-muted/50 text-left text-xs uppercase text-muted-foreground">
                  <th className="w-10 p-2" />
                  <th className="p-2">Item</th>
                  <th className="p-2">Group</th>
                  <th className="p-2 text-right">Stock</th>
                  <th className="p-2 text-right">Transfer qty</th>
                </tr>
              </thead>
              <tbody>
                {allRows.map((r) => (
                  <tr key={r.itemCode} className="border-b border-border/60">
                    <td className="p-2">
                      <input
                        type="checkbox"
                        disabled={r.transferBlocked}
                        checked={selected.has(r.itemCode)}
                        onChange={() => toggleRow(r)}
                      />
                    </td>
                    <td className="p-2">
                      <div className="font-medium">{r.itemCode}</div>
                      <div className="text-xs text-muted-foreground">{r.itemName}</div>
                      {r.transferBlocked && (
                        <span className="text-xs text-amber-600">Use roll transfer</span>
                      )}
                    </td>
                    <td className="p-2 text-xs">{r.groupName}</td>
                    <td className="p-2 text-right tabular-nums">{r.stockInHand.toFixed(2)}</td>
                    <td className="p-2">
                      <Input
                        className="ml-auto h-8 w-28 bg-background text-right tabular-nums"
                        type="number"
                        min={0}
                        step="0.01"
                        disabled={!selected.has(r.itemCode)}
                        value={qty[r.itemCode] ?? ""}
                        onChange={(e) => setQty((m) => ({ ...m, [r.itemCode]: e.target.value }))}
                      />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          </DesktopOnly>
          {itemsQuery.data?.hasMore && (
            <Button type="button" variant="outline" size="sm" onClick={() => setPage((p) => p + 1)}>
              Load more
            </Button>
          )}
        </div>
      )}
    </div>
  );
}