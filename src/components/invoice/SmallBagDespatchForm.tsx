import { useEffect, useMemo, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Loader2, PackagePlus, Pencil, RefreshCw, RotateCcw, Save, Trash2 } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { getMrnCompanies } from "@/lib/mrn-api";
import {
  deleteSmallBagDespatch,
  getFibcInternalCompanies,
  getSmallBagParties,
  getSmallBagPending,
  getSmallBagRecent,
  saveSmallBagDespatch,
  updateSmallBagDespatch,
  updateSmallBagInternal,
  type SmallBagDespatchRow,
  type SmallBagPendingBail,
} from "@/lib/invoice-rule-api";
import { walkDate } from "@/lib/test-walk";

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring";
const cellInput = "h-8 w-24 rounded border border-input bg-background px-2 text-right text-sm tabular-nums";

type Qty = { pcs: string; weight: string };

type GridRow = {
  transId: number;
  sysDate: string;
  partyName: string;
  marketingOrdNo: string;
  buyerOrdNo: string;
  bailNo: string;
  leftPcs: number;
  leftWt: number;
  palatWt: number;
  bagSize: string;
  remark: string;
  internalBailNo: string;
  itemCode: string;
  edited?: boolean;
};

function fmt(value: number, digits = 3) {
  return value.toLocaleString("en-IN", { maximumFractionDigits: digits });
}

function daysSince(date: string) {
  return (Date.now() - new Date(`${date}T00:00:00`).getTime()) / 86_400_000;
}

function fromPending(bail: SmallBagPendingBail): GridRow {
  return {
    transId: bail.TransId,
    sysDate: bail.SysDate,
    partyName: bail.PartyName,
    marketingOrdNo: bail.MarketingOrdNo,
    buyerOrdNo: bail.BuyerOrdNo,
    bailNo: bail.BailNo,
    leftPcs: Number(bail.BailPcs),
    leftWt: Number(bail.BailWt),
    palatWt: Number(bail.PalatWt ?? 0),
    bagSize: bail.BagSize,
    remark: bail.Remark,
    internalBailNo: bail.InternalBailNo,
    itemCode: bail.ItemCode,
  };
}

function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="space-y-1.5">
      <Label>{label}</Label>
      {children}
    </div>
  );
}

export function SmallBagDespatchForm() {
  const queryClient = useQueryClient();
  const [company, setCompany] = useState("");
  const [date, setDate] = useState(walkDate());
  const [parties, setParties] = useState<string[]>([]);
  const [invoiceNo, setInvoiceNo] = useState("");
  const [remarks, setRemarks] = useState("");
  const [internal, setInternal] = useState(false);
  const [receiving, setReceiving] = useState("");
  const [packingList, setPackingList] = useState("");
  const [ticked, setTicked] = useState<Set<number>>(new Set());
  const [qty, setQty] = useState<Record<number, Qty>>({});
  const [busy, setBusy] = useState(false);
  const [editing, setEditing] = useState<SmallBagDespatchRow | null>(null);
  const [loadedMore, setLoadedMore] = useState(false);

  const companies = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies, staleTime: 30 * 60_000 });
  const internals = useQuery({ queryKey: ["fibc-internal-companies"], queryFn: getFibcInternalCompanies, staleTime: 30 * 60_000, enabled: internal });
  const partyList = useQuery({ queryKey: ["small-bag-parties", company], queryFn: () => getSmallBagParties(company), enabled: Boolean(company) });
  const pendingParties = editing ? [editing.PartyName] : parties;
  const pending = useQuery({
    queryKey: ["small-bag-pending", company, pendingParties],
    queryFn: () => getSmallBagPending(company, pendingParties),
    enabled: Boolean(company) && pendingParties.length > 0,
  });
  const recent = useQuery({
    queryKey: ["small-bag-recent", company, date],
    queryFn: () => getSmallBagRecent(company, date),
    enabled: Boolean(company),
  });

  useEffect(() => {
    if (pending.error instanceof Error) toast.error(pending.error.message);
  }, [pending.error]);

  const rows = useMemo<GridRow[]>(() => {
    const bails = (pending.data ?? []).map(fromPending);
    if (!editing) return bails;
    const same = bails.find((b) => b.transId === editing.BagEntryId);
    const own: GridRow = {
      transId: editing.BagEntryId,
      sysDate: editing.SysDate,
      partyName: editing.PartyName,
      marketingOrdNo: editing.MarketingOrdNo,
      buyerOrdNo: editing.BuyerOrdNo,
      bailNo: editing.BailNo,
      leftPcs: Number(editing.PCS ?? 0) + (same?.leftPcs ?? 0),
      leftWt: Number(editing.Weight ?? 0) + (same?.leftWt ?? 0),
      palatWt: 0,
      bagSize: same?.bagSize ?? "",
      remark: same?.remark ?? "",
      internalBailNo: same?.internalBailNo ?? "",
      itemCode: same?.itemCode ?? "",
      edited: true,
    };
    return [own, ...(loadedMore ? bails.filter((b) => b.transId !== editing.BagEntryId) : [])];
  }, [pending.data, editing, loadedMore]);

  function amount(row: GridRow): Qty {
    return qty[row.transId] ?? { pcs: String(row.leftPcs), weight: String(row.leftWt) };
  }

  const chosen = rows.filter((row) => ticked.has(row.transId));
  const totalPcs = chosen.reduce((sum, row) => sum + (Number(amount(row).pcs) || 0), 0);
  const totalKg = chosen.reduce((sum, row) => sum + (Number(amount(row).weight) || 0), 0);
  const allTicked = rows.length > 0 && rows.every((row) => ticked.has(row.transId));

  function toggle(id: number) {
    setTicked((current) => {
      const next = new Set(current);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  }

  function toggleParty(name: string) {
    setParties((current) => (current.includes(name) ? current.filter((p) => p !== name) : [...current, name]));
    setTicked(new Set());
  }

  function clearForm() {
    setParties([]);
    setInvoiceNo("");
    setRemarks("");
    setInternal(false);
    setReceiving("");
    setTicked(new Set());
    setQty({});
    setEditing(null);
    setLoadedMore(false);
  }

  function init() {
    clearForm();
    setPackingList("");
    setDate(walkDate());
  }

  function startEdit(row: SmallBagDespatchRow) {
    if (!row.BagEntryId) {
      toast.error(`Bail ${row.BailNo} was not found in small bag bailing entry, so it cannot be edited here.`);
      return;
    }
    clearForm();
    setEditing(row);
    setDate(row.SysDate);
    setInvoiceNo(row.InvNo ?? "");
    setRemarks(row.Remarks ?? "");
    setPackingList(row.PACKINGLISTNO ?? "");
    setInternal(Boolean(row.ReceivingCompany));
    setReceiving(row.ReceivingCompany ?? "");
    setTicked(new Set([row.BagEntryId]));
    setQty({ [row.BagEntryId]: { pcs: String(row.PCS ?? 0), weight: String(row.Weight ?? 0) } });
    window.scrollTo({ top: 0, behavior: "smooth" });
  }

  function check(): string | null {
    if (!company) return "Choose a company.";
    if (!invoiceNo.trim()) return "Please enter Inv No..";
    if (internal && !receiving.trim()) return "Please Select Inter Company Name";
    for (const row of chosen) {
      const { pcs, weight } = amount(row);
      if (!(Number(pcs) > 0) || !(Number(weight) > 0)) return `Enter pcs and weight for bail ${row.bailNo}.`;
      if (Number(pcs) > row.leftPcs) return `Bail ${row.bailNo} has only ${fmt(row.leftPcs, 0)} pcs left to despatch.`;
      if (Number(weight) > row.leftWt + 0.001) return `Bail ${row.bailNo} has only ${fmt(row.leftWt)} kg left to despatch.`;
    }
    return null;
  }

  const body = () => ({
    companyName: company,
    despatchDate: date,
    invoiceNo: invoiceNo.trim(),
    remarks,
    internalMove: internal,
    receivingCompany: receiving.trim(),
    bails: chosen.map((row) => ({ transId: row.transId, ...amount(row), palletWt: String(row.palatWt) })),
  });

  async function refresh() {
    await queryClient.invalidateQueries({ queryKey: ["small-bag-pending"] });
    await queryClient.invalidateQueries({ queryKey: ["small-bag-recent"] });
  }

  async function run(action: () => Promise<{ message: string; packingListNo?: string }>, after: (packing?: string) => void) {
    setBusy(true);
    try {
      const result = await action();
      toast.success(result.message);
      after(result.packingListNo);
      await refresh();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Request failed");
    } finally {
      setBusy(false);
    }
  }

  function save() {
    const problem = check() ?? (chosen.length === 0 ? "Tick at least one bail to despatch." : null);
    if (problem) {
      toast.error(problem);
      return;
    }
    const ask = internal ? `Do you want to save Despatch entry to ${receiving} ?` : "Do you want to save Despatch entry ?";
    if (!window.confirm(`${ask}\n${chosen.length} bail(s), ${fmt(totalPcs, 0)} pcs, ${fmt(totalKg)} kg.`)) return;
    const keepParties = parties;
    void run(() => saveSmallBagDespatch(body()), (packing) => {
      clearForm();
      setParties(keepParties);
      setPackingList(packing ?? "");
    });
  }

  function update() {
    if (!editing) return;
    const problem = check();
    if (problem) {
      toast.error(problem);
      return;
    }
    const note = chosen.length === 0 ? "\nNothing is ticked, so this row will be removed from the packing list." : `\n${chosen.length} bail row(s), ${fmt(totalKg)} kg.`;
    if (!window.confirm(`Update despatch of bail ${editing.BailNo} on packing list ${packingList}?${note}`)) return;
    void run(() => updateSmallBagDespatch({ ...body(), transId: editing.TransId }), init);
  }

  function remove() {
    if (!editing) return;
    if (!window.confirm(`Delete despatch of bail ${editing.BailNo} (${fmt(Number(editing.Weight ?? 0))} kg)? The weight goes back to Small Bag Godown.`)) return;
    void run(() => deleteSmallBagDespatch(company, editing.TransId), init);
  }

  function loadBails() {
    if (!editing) return;
    if (daysSince(editing.SysDate) > 7) {
      toast.error("Despatch date is more than 7 days.Updation in packing list is not allowed");
      return;
    }
    setLoadedMore(true);
    void pending.refetch();
  }

  const headings = ["Date", "Party name", "Marketing ord no", "Buyer ord no", "Bail no", "Bail pcs", "Bail wt", "Pallet wt", "Bag size", "Order remarks", "Inter. bail no", "Bag item"];

  return (
    <div className="mx-auto max-w-7xl space-y-5">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Small bag despatch entry</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          FrmSmallBagBailForDespatch. Pick the parties, tick the bails, and cut pcs or weight down if only part of a bail goes. One packing list number is generated, and the weight leaves Small Bag Godown and lands on Despatch.
          Double-click a saved despatch below to change or delete it.
        </p>
      </div>

      {editing && (
        <div className="flex flex-wrap items-center gap-2 rounded-md border border-amber-300 bg-amber-50 px-3 py-2 text-sm text-amber-900 dark:border-amber-700 dark:bg-amber-950/40 dark:text-amber-200">
          <Pencil className="h-4 w-4" />
          Editing bail <strong>{editing.BailNo}</strong> of {editing.PartyName}, packing list <strong>{editing.PACKINGLISTNO}</strong>. Update replaces this row with the ticked rows below.
          <Button type="button" variant="ghost" size="sm" className="ml-auto" onClick={init}>Cancel edit</Button>
        </div>
      )}

      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <Field label="Company name">
          <select className={fieldClass} value={company} disabled={Boolean(editing)} onChange={(e) => { setCompany(e.target.value); clearForm(); }}>
            <option value="">Choose company</option>
            {(companies.data ?? []).map((name) => <option key={name} value={name}>{name}</option>)}
          </select>
        </Field>
        <Field label="Date">
          <Input type="date" value={date} max={walkDate()} disabled={Boolean(editing)} onChange={(e) => setDate(e.target.value)} />
        </Field>
        <Field label="Inv no">
          <Input value={invoiceNo} onChange={(e) => setInvoiceNo(e.target.value)} />
        </Field>
        <Field label="Remarks">
          <Input value={remarks} onChange={(e) => setRemarks(e.target.value)} />
        </Field>
      </div>

      <div className="flex flex-wrap items-end gap-4">
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" checked={internal} onChange={(e) => { setInternal(e.target.checked); if (!e.target.checked) setReceiving(""); }} />
          Is internal despatch
        </label>
        {internal && (
          <div className="flex w-full max-w-xl items-end gap-2">
            <div className="flex-1 space-y-1.5">
              <Label>Inter company name</Label>
              <Input list="small-bag-internal-companies" value={receiving} onChange={(e) => setReceiving(e.target.value)} placeholder="Receiving company" />
              <datalist id="small-bag-internal-companies">
                {(internals.data ?? []).map((name) => <option key={name} value={name} />)}
              </datalist>
            </div>
          </div>
        )}
        {packingList && (
          <Button
            type="button"
            variant="outline"
            disabled={busy || !company}
            onClick={() => void run(() => updateSmallBagInternal(company, packingList, internal ? receiving.trim() : ""), () => undefined)}
          >
            Update internal company
          </Button>
        )}
        <div className="w-56 space-y-1.5">
          <Label>Packing list no</Label>
          <Input value={packingList} readOnly placeholder="Generated on save" className="bg-muted/40" />
        </div>
      </div>

      {!editing && (
        <div className="space-y-2">
          <div className="flex items-center justify-between gap-2">
            <Label>Party name</Label>
            <Button type="button" variant="ghost" size="sm" disabled={!company || pending.isFetching || parties.length === 0} onClick={() => void pending.refetch()}>
              <RefreshCw className="mr-1 h-4 w-4" /> Reload bails
            </Button>
          </div>
          {!company ? (
            <p className="text-sm text-muted-foreground">Choose a company to list the small bag parties.</p>
          ) : partyList.isLoading ? (
            <p className="text-sm text-muted-foreground">Loading parties…</p>
          ) : (partyList.data ?? []).length === 0 ? (
            <p className="text-sm text-muted-foreground">No small bag bails are entered for this company.</p>
          ) : (
            <div className="flex max-h-40 flex-wrap gap-2 overflow-y-auto">
              {(partyList.data ?? []).map((name) => (
                <button
                  key={name}
                  type="button"
                  onClick={() => toggleParty(name)}
                  className={`rounded-full border px-3 py-1 text-sm ${parties.includes(name) ? "border-primary bg-primary text-primary-foreground" : "border-input bg-background"}`}
                >
                  {name}
                </button>
              ))}
            </div>
          )}
        </div>
      )}

      <div className="overflow-x-auto rounded-md border">
        <table className="w-full text-sm">
          <thead className="bg-muted/40 text-left">
            <tr>
              <th className="w-10 px-2 py-2">
                <input
                  type="checkbox"
                  aria-label="Tick all bails"
                  checked={allTicked}
                  disabled={rows.length === 0}
                  onChange={() => setTicked(allTicked ? new Set() : new Set(rows.map((row) => row.transId)))}
                />
              </th>
              {headings.map((heading) => <th key={heading} className="whitespace-nowrap px-2 py-2 font-medium">{heading}</th>)}
            </tr>
          </thead>
          <tbody>
            {rows.length === 0 ? (
              <tr>
                <td colSpan={headings.length + 1} className="px-2 py-6 text-center text-muted-foreground">
                  {!company ? "No bails loaded." : parties.length === 0 ? "Pick a party above to list its bails." : pending.isLoading ? "Loading bails…" : "No bails are waiting for despatch for these parties."}
                </td>
              </tr>
            ) : (
              rows.map((row) => {
                const on = ticked.has(row.transId);
                const q = amount(row);
                return (
                  <tr key={row.transId} className={`border-t ${row.edited ? "bg-amber-50/70 dark:bg-amber-950/30" : on ? "bg-primary/5" : ""}`}>
                    <td className="px-2 py-1.5"><input type="checkbox" aria-label={`Tick ${row.bailNo}`} checked={on} onChange={() => toggle(row.transId)} /></td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.sysDate}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.partyName}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.marketingOrdNo}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.buyerOrdNo}</td>
                    <td className="whitespace-nowrap px-2 py-1.5 font-medium">{row.bailNo}</td>
                    <td className="px-2 py-1">
                      <input
                        className={cellInput}
                        inputMode="numeric"
                        title={`${fmt(row.leftPcs, 0)} pcs left`}
                        value={q.pcs}
                        onChange={(ev) => setQty((current) => ({ ...current, [row.transId]: { ...q, pcs: ev.target.value.replace(/\D/g, "") } }))}
                      />
                    </td>
                    <td className="px-2 py-1">
                      <input
                        className={cellInput}
                        inputMode="decimal"
                        title={`${fmt(row.leftWt)} kg left`}
                        value={q.weight}
                        onChange={(ev) => setQty((current) => ({ ...current, [row.transId]: { ...q, weight: ev.target.value.replace(/[^\d.]/g, "") } }))}
                      />
                    </td>
                    <td className="px-2 py-1.5 text-right tabular-nums">{fmt(row.palatWt)}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.bagSize}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.remark}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.internalBailNo}</td>
                    <td className="whitespace-nowrap px-2 py-1.5 text-muted-foreground">{row.itemCode || "—"}</td>
                  </tr>
                );
              })
            )}
          </tbody>
        </table>
      </div>

      <div className="flex flex-wrap items-center gap-3">
        <Button type="button" variant="outline" onClick={init}><RotateCcw className="mr-1.5 h-4 w-4" /> New</Button>
        {editing ? (
          <>
            <Button type="button" disabled={busy} onClick={update}>
              {busy ? <Loader2 className="mr-1.5 h-4 w-4 animate-spin" /> : <Save className="mr-1.5 h-4 w-4" />} Update
            </Button>
            <Button type="button" variant="destructive" disabled={busy} onClick={remove}><Trash2 className="mr-1.5 h-4 w-4" /> Delete</Button>
            <Button type="button" variant="outline" disabled={busy || loadedMore} onClick={loadBails}><PackagePlus className="mr-1.5 h-4 w-4" /> Load bails</Button>
          </>
        ) : (
          <Button type="button" disabled={busy || chosen.length === 0} onClick={save}>
            {busy ? <Loader2 className="mr-1.5 h-4 w-4 animate-spin" /> : <Save className="mr-1.5 h-4 w-4" />}
            Save despatch
          </Button>
        )}
        <div className="ml-auto flex items-center gap-4 text-sm">
          <span>Ticked <strong>{chosen.length}</strong> bail{chosen.length === 1 ? "" : "s"}</span>
          <span>Total pcs <strong className="tabular-nums">{fmt(totalPcs, 0)}</strong></span>
          <span>Total wt <strong className="tabular-nums">{fmt(totalKg)} kg</strong></span>
        </div>
      </div>

      <div className="space-y-2">
        <div>
          <h2 className="text-lg font-semibold">Saved despatches this month</h2>
          <p className="text-xs text-muted-foreground">From the 1st of the despatch date's month. Double-click a row to update or delete it.</p>
        </div>
        <div className="max-h-80 overflow-auto rounded-md border">
          <table className="w-full text-sm">
            <thead className="sticky top-0 bg-muted text-left">
              <tr>
                {["Date", "Party", "Marketing ord no", "Buyer ord no", "Bail no", "Pcs", "Weight", "Inv no", "Packing list", "Receiving company", "Remarks"].map((heading) => (
                  <th key={heading} className="whitespace-nowrap px-2 py-2 font-medium">{heading}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {(recent.data ?? []).length === 0 ? (
                <tr><td colSpan={11} className="px-2 py-6 text-center text-muted-foreground">{company ? (recent.isLoading ? "Loading…" : "No despatches this month.") : "Choose a company."}</td></tr>
              ) : (
                (recent.data ?? []).map((row) => (
                  <tr
                    key={row.TransId}
                    onDoubleClick={() => startEdit(row)}
                    title="Double-click to edit"
                    className={`cursor-pointer border-t hover:bg-muted/50 ${editing?.TransId === row.TransId ? "bg-amber-50 dark:bg-amber-950/30" : ""}`}
                  >
                    <td className="whitespace-nowrap px-2 py-1.5">{row.SysDate}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.PartyName}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.MarketingOrdNo}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.BuyerOrdNo}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.BailNo}</td>
                    <td className="px-2 py-1.5 text-right tabular-nums">{fmt(Number(row.PCS ?? 0), 0)}</td>
                    <td className="px-2 py-1.5 text-right tabular-nums">{fmt(Number(row.Weight ?? 0))}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.InvNo}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.PACKINGLISTNO}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.ReceivingCompany}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.Remarks}</td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}
