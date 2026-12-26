import { useCallback, useEffect, useMemo, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowRightLeft, ListOrdered, Loader2, PackagePlus, Pencil, RefreshCw, RotateCcw, Save, Trash2 } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/lib/auth-context";
import { DesktopOnly, PhoneField, PhoneOnly, PhoneStrip } from "@/components/phone-entry";
import { getMrnCompanies } from "@/lib/mrn-api";
import {
  deleteFibcDespatch,
  getFibcInternalCompanies,
  getFibcPending,
  getFibcRecent,
  getFibcTransferOrders,
  renumberFibcExcise,
  saveFibcDespatch,
  transferFibcBails,
  updateFibcDespatch,
  updateFibcPackingList,
  type FibcDespatchRow,
  type FibcPendingBail,
} from "@/lib/invoice-rule-api";
import { WALK_COMPANY, walkDate, walkLoadDate } from "@/lib/test-walk";
import { useWalkApply } from "@/lib/test-walk-bus";

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring";
const cellInput = "h-8 w-24 rounded border border-input bg-background px-2 text-sm";

type Extra = { palletWt: string; coverWt: string; printLabel: string; colour: string };

function fmt(value: number, digits = 3) {
  return value.toLocaleString("en-IN", { maximumFractionDigits: digits });
}

function daysSince(date: string) {
  return (Date.now() - new Date(`${date}T00:00:00`).getTime()) / 86_400_000;
}

function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="space-y-1.5">
      <Label>{label}</Label>
      {children}
    </div>
  );
}

export function FibcDespatchForm() {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const [company, setCompany] = useState("");
  const [date, setDate] = useState(walkDate());
  const [parties, setParties] = useState<string[]>([]);
  const [invoiceNo, setInvoiceNo] = useState("");
  const [exciseNo, setExciseNo] = useState("");
  const [vehicle, setVehicle] = useState("");
  const [remarks, setRemarks] = useState("");
  const [colour, setColour] = useState("");
  const [container, setContainer] = useState("");
  const [internal, setInternal] = useState(false);
  const [receiving, setReceiving] = useState("");
  const [packingList, setPackingList] = useState("");
  const [ticked, setTicked] = useState<Set<number>>(new Set());
  const [extras, setExtras] = useState<Record<number, Extra>>({});
  const [busy, setBusy] = useState(false);
  const [dataFrom, setDataFrom] = useState("");
  const [recentFrom, setRecentFrom] = useState<string | undefined>(undefined);
  const [walkTick, setWalkTick] = useState<string[]>([]);
  const [editing, setEditing] = useState<FibcDespatchRow | null>(null);
  const [editCover, setEditCover] = useState("");
  const [editLabel, setEditLabel] = useState("");
  const [loadedMore, setLoadedMore] = useState(false);
  const [transferOn, setTransferOn] = useState(false);
  const [toParty, setToParty] = useState("");
  const [toBuyerOrder, setToBuyerOrder] = useState("");
  const [toMarketingOrder, setToMarketingOrder] = useState("");

  const companies = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies, staleTime: 30 * 60_000 });
  const internals = useQuery({ queryKey: ["fibc-internal-companies"], queryFn: getFibcInternalCompanies, staleTime: 30 * 60_000, enabled: internal });
  const pending = useQuery({
    queryKey: ["fibc-pending", company, date],
    queryFn: () => getFibcPending(company, date),
    enabled: Boolean(company && date),
  });
  const recent = useQuery({
    queryKey: ["fibc-recent", company, recentFrom ?? ""],
    queryFn: () => getFibcRecent(company, recentFrom),
    enabled: Boolean(company),
  });
  const transferOrders = useQuery({
    queryKey: ["fibc-transfer-orders", company],
    queryFn: () => getFibcTransferOrders(company),
    enabled: Boolean(company && transferOn),
  });

  useEffect(() => {
    if (pending.error instanceof Error) toast.error(pending.error.message);
  }, [pending.error]);

  useWalkApply([35, 131], useCallback(() => {
    setEditing(null);
    setCompany(WALK_COMPANY);
    setDate(walkLoadDate());
    setParties(["ZZ Test Buyer"]);
    setInvoiceNo("ZZT-FIBC-1");
    setWalkTick(["ZZT-BAIL-01"]);
  }, []));

  const allBails = pending.data ?? [];
  const partyCounts = useMemo(() => {
    const counts = new Map<string, number>();
    for (const bail of allBails) counts.set(bail.partyName, (counts.get(bail.partyName) ?? 0) + 1);
    return [...counts.entries()].sort((a, b) => a[0].localeCompare(b[0]));
  }, [allBails]);
  const rows = useMemo(() => {
    if (editing) return loadedMore ? allBails.filter((bail) => bail.partyName === editing.PartyName) : [];
    return allBails.filter((bail) => parties.includes(bail.partyName));
  }, [allBails, parties, editing, loadedMore]);

  useEffect(() => {
    if (walkTick.length === 0 || rows.length === 0) return;
    const ids = rows.filter((row) => walkTick.includes(row.bailNo)).map((row) => row.transId);
    if (ids.length > 0) {
      setTicked(new Set(ids));
      setWalkTick([]);
    }
  }, [rows, walkTick]);

  const chosen = rows.filter((row) => ticked.has(row.transId));
  const totalPcs = chosen.reduce((sum, row) => sum + row.bailPcs, 0);
  const totalKg = chosen.reduce((sum, row) => sum + row.bailWt, 0);
  const allTicked = rows.length > 0 && rows.every((row) => ticked.has(row.transId));

  const orderParties = useMemo(() => [...new Set((transferOrders.data ?? []).map((o) => o.PartyName))].sort(), [transferOrders.data]);
  const partyOrders = (transferOrders.data ?? []).filter((o) => o.PartyName === toParty);

  function extra(row: FibcPendingBail): Extra {
    return extras[row.transId] ?? { palletWt: String(row.palatWt || ""), coverWt: "", printLabel: "", colour: "" };
  }

  function patchExtra(row: FibcPendingBail, next: Partial<Extra>) {
    setExtras((current) => ({ ...current, [row.transId]: { ...extra(row), ...next } }));
  }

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

  function applyColour() {
    if (rows.length === 0) return;
    setExtras((current) => {
      const next = { ...current };
      for (const row of rows) next[row.transId] = { ...extra(row), colour };
      return next;
    });
    toast.success("Colour applied to all rows.");
  }

  function clearForm() {
    setParties([]);
    setInvoiceNo("");
    setExciseNo("");
    setVehicle("");
    setRemarks("");
    setColour("");
    setContainer("");
    setInternal(false);
    setReceiving("");
    setTicked(new Set());
    setExtras({});
    setEditing(null);
    setEditCover("");
    setEditLabel("");
    setLoadedMore(false);
  }

  function init() {
    clearForm();
    setPackingList("");
    setDate(walkDate());
  }

  function startEdit(row: FibcDespatchRow) {
    clearForm();
    setEditing(row);
    setDate(row.sysdate);
    setInvoiceNo(row.InvNo ?? "");
    setExciseNo(row.ExciseNo == null ? "" : String(row.ExciseNo));
    setVehicle(row.vVehicleNo ?? "");
    setRemarks(row.Remarks ?? "");
    setColour(row.Color ?? "");
    setContainer(row.ContainerNo ?? "");
    setPackingList(row.PACKINGLISTNO ?? "");
    setInternal(Boolean(row.ReceivingCompany));
    setReceiving(row.ReceivingCompany ?? "");
    setEditCover(row.BailCoverWt == null ? "" : String(row.BailCoverWt));
    setEditLabel(row.PrintLable ?? "");
    window.scrollTo({ top: 0, behavior: "smooth" });
  }

  async function refresh() {
    await queryClient.invalidateQueries({ queryKey: ["fibc-pending"] });
    await queryClient.invalidateQueries({ queryKey: ["fibc-recent"] });
  }

  async function run(action: () => Promise<{ message: string }>, after?: () => void) {
    setBusy(true);
    try {
      const result = await action();
      toast.success(result.message);
      after?.();
      await refresh();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Request failed");
    } finally {
      setBusy(false);
    }
  }

  async function save() {
    if (!company) {
      toast.error("Choose a company.");
      return;
    }
    if (!invoiceNo.trim()) {
      toast.error("Please write Invoice Number.");
      return;
    }
    if (chosen.length === 0) {
      toast.error("Please select any Row for Despatch");
      return;
    }
    if (internal && !receiving.trim()) {
      toast.error("Please Select Inter Company Name");
      return;
    }
    const ask = internal ? `Do you want to save Despatch entry to ${receiving} ?` : "Do you want to save Despatch entry ?";
    if (!window.confirm(`${ask}\n${chosen.length} bail(s), ${fmt(totalPcs, 0)} pcs, ${fmt(totalKg)} kg.`)) return;
    setBusy(true);
    try {
      const result = await saveFibcDespatch({
        companyName: company,
        despatchDate: date,
        invoiceNo: invoiceNo.trim(),
        exciseNo,
        vehicle,
        remarks,
        containerNo: container,
        internalMove: internal,
        receivingCompany: receiving,
        userName: user?.username ?? "",
        bails: chosen.map((row) => ({ transId: row.transId, ...extra(row) })),
      });
      toast.success(result.message);
      const keepParties = parties;
      clearForm();
      setParties(keepParties);
      setPackingList(result.packingListNo);
      await refresh();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Save failed");
    } finally {
      setBusy(false);
    }
  }

  function update() {
    if (!editing) return;
    if (internal && !receiving.trim()) {
      toast.error("Please Select Inter Company Name");
      return;
    }
    const added = chosen.length > 0 ? `\nAlso adds ${chosen.length} bail(s), ${fmt(totalKg)} kg, to packing list ${packingList}.` : "";
    if (!window.confirm(`Update despatch of bail ${editing.BailNo}?${added}`)) return;
    void run(
      () => updateFibcDespatch({
        companyName: company,
        transId: editing.transid,
        packingListNo: packingList,
        invoiceNo: invoiceNo.trim(),
        remarks,
        vehicle,
        printLabel: editLabel,
        exciseNo,
        containerNo: container,
        coverWt: editCover,
        colour,
        internalMove: internal,
        receivingCompany: receiving,
        userName: user?.username ?? "",
        addBails: chosen.map((row) => ({ transId: row.transId, ...extra(row) })),
      }),
      init,
    );
  }

  function remove() {
    if (!editing) return;
    if (!window.confirm(`Delete despatch of bail ${editing.BailNo} (${fmt(Number(editing.Wt ?? 0))} kg)? The bail goes back to FIBC Bag Godown.`)) return;
    void run(() => deleteFibcDespatch(company, editing.transid), init);
  }

  function loadBails() {
    if (!editing) return;
    if (daysSince(editing.sysdate) > 7) {
      toast.error("Despatch date is more than 7 days.Updation in packing list is not allowed");
      return;
    }
    setLoadedMore(true);
    setTicked(new Set());
    void pending.refetch();
  }

  function transfer() {
    if (!toParty || !toBuyerOrder || !toMarketingOrder) {
      toast.error("Choose the party, buyer ord no and marketing ord no to transfer to.");
      return;
    }
    if (chosen.length === 0) {
      toast.error("Tick the bails to transfer.");
      return;
    }
    if (!window.confirm(`Transfer ${chosen.length} bail(s) to ${toParty}, order ${toBuyerOrder}? They get new bail numbers.`)) return;
    void run(
      () => transferFibcBails({
        companyName: company,
        transferDate: date,
        partyName: toParty,
        buyerOrdNo: toBuyerOrder,
        marketingOrdNo: toMarketingOrder,
        userName: user?.username ?? "",
        transIds: chosen.map((row) => row.transId),
      }),
      () => {
        setTicked(new Set());
        setParties((current) => (current.includes(toParty) ? current : [...current, toParty]));
      },
    );
  }

  const headings = ["Date", "Party name", "Marketing ord no", "Buyer ord no", "Bail no", "Bail pcs", "Bail wt", "Pallet wt", "Cover wt", "Print label", "Colour", "Bag item"];

  return (
    <div className="mx-auto max-w-7xl space-y-5">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">FIBC despatch entry</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          FrmFIBCDespatchEntry. Pick the parties, tick the bails, and save. One packing list number is generated for the ticked bails, and their weight leaves FIBC Bag Godown and lands on Despatch.
          Double-click a saved despatch below to change or delete it.
        </p>
      </div>

      {editing && (
        <div className="flex flex-wrap items-center gap-2 rounded-md border border-amber-300 bg-amber-50 px-3 py-2 text-sm text-amber-900 dark:border-amber-700 dark:bg-amber-950/40 dark:text-amber-200">
          <Pencil className="h-4 w-4" />
          Editing bail <strong>{editing.BailNo}</strong> of {editing.PartyName}, packing list <strong>{editing.PACKINGLISTNO}</strong>. Header changes apply to the whole packing list.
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
          <Input type="date" value={date} max={walkDate()} disabled={Boolean(editing)} onChange={(e) => { setDate(e.target.value); setTicked(new Set()); }} />
        </Field>
        <Field label="Invoice no">
          <div className="flex gap-2">
            <Input value={invoiceNo} onChange={(e) => setInvoiceNo(e.target.value)} />
            {editing && (
              <Button type="button" variant="outline" disabled={busy || !invoiceNo.trim()} onClick={() => void run(() => updateFibcPackingList(company, packingList, { invoiceNo: invoiceNo.trim() }))}>
                Update Inv No
              </Button>
            )}
          </div>
        </Field>
        <Field label="Excise no">
          <Input value={exciseNo} inputMode="numeric" placeholder="Starts at 1" onChange={(e) => setExciseNo(e.target.value.replace(/\D/g, ""))} />
        </Field>
        <Field label="Vehicle number">
          <Input value={vehicle} onChange={(e) => setVehicle(e.target.value)} />
        </Field>
        <Field label="Container no">
          <Input value={container} onChange={(e) => setContainer(e.target.value)} />
        </Field>
        <Field label="Color">
          <div className="flex gap-2">
            <Input value={colour} onChange={(e) => setColour(e.target.value)} />
            <Button type="button" variant="outline" disabled={rows.length === 0 || !colour.trim()} onClick={applyColour}>Apply to all rows</Button>
          </div>
        </Field>
        <Field label="Remarks">
          <Input value={remarks} onChange={(e) => setRemarks(e.target.value.toUpperCase())} />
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
              <Input list="fibc-internal-companies" value={receiving} onChange={(e) => setReceiving(e.target.value)} placeholder="Receiving company" />
              <datalist id="fibc-internal-companies">
                {(internals.data ?? []).map((name) => <option key={name} value={name} />)}
              </datalist>
            </div>
            {editing && (
              <Button type="button" variant="outline" disabled={busy} onClick={() => void run(() => updateFibcPackingList(company, packingList, { receivingCompany: receiving.trim() }))}>
                Update Internal
              </Button>
            )}
          </div>
        )}
        <div className="w-56 space-y-1.5">
          <Label>Packing list no</Label>
          <Input value={packingList} readOnly placeholder="Generated on save" className="bg-muted/40" />
        </div>
        {!editing && (
          <label className="flex items-center gap-2 text-sm">
            <input type="checkbox" checked={transferOn} disabled={!company} onChange={(e) => setTransferOn(e.target.checked)} />
            Is bail transfer
          </label>
        )}
      </div>

      {transferOn && !editing && (
        <div className="space-y-3 rounded-md border p-3">
          <p className="text-sm text-muted-foreground">
            Move the ticked bails to another FIBC order that still has bags to despatch. Each bail gets a new number for that order, and the move is logged in FIBCBailTransfer. Both orders must have the same bag item.
          </p>
          <div className="grid gap-3 sm:grid-cols-3">
            <Field label="To party">
              <select className={fieldClass} value={toParty} onChange={(e) => { setToParty(e.target.value); setToBuyerOrder(""); setToMarketingOrder(""); }}>
                <option value="">{transferOrders.isLoading ? "Loading…" : orderParties.length === 0 ? "No open FIBC orders" : "Choose party"}</option>
                {orderParties.map((name) => <option key={name} value={name}>{name}</option>)}
              </select>
            </Field>
            <Field label="Buyer ord no">
              <select
                className={fieldClass}
                value={toBuyerOrder}
                disabled={!toParty}
                onChange={(e) => {
                  setToBuyerOrder(e.target.value);
                  setToMarketingOrder(partyOrders.find((o) => o.PONO === e.target.value)?.MarketingOrdNo ?? "");
                }}
              >
                <option value="">Choose order</option>
                {partyOrders.map((o) => <option key={`${o.PONO}|${o.MarketingOrdNo}`} value={o.PONO}>{o.PONO} · {fmt(Number(o.BagPcs), 0)} pcs left</option>)}
              </select>
            </Field>
            <Field label="Marketing ord no">
              <select className={fieldClass} value={toMarketingOrder} disabled={!toBuyerOrder} onChange={(e) => setToMarketingOrder(e.target.value)}>
                <option value="">Choose</option>
                {partyOrders.filter((o) => o.PONO === toBuyerOrder).map((o) => <option key={o.MarketingOrdNo} value={o.MarketingOrdNo}>{o.MarketingOrdNo}</option>)}
              </select>
            </Field>
          </div>
          <Button type="button" variant="secondary" disabled={busy || chosen.length === 0 || !toMarketingOrder} onClick={transfer}>
            <ArrowRightLeft className="mr-1.5 h-4 w-4" /> Transfer {chosen.length || ""} ticked bail{chosen.length === 1 ? "" : "s"}
          </Button>
        </div>
      )}

      {!editing && (
        <div className="space-y-2">
          <div className="flex items-center justify-between gap-2">
            <Label>Party name</Label>
            <Button type="button" variant="ghost" size="sm" disabled={!company || pending.isFetching} onClick={() => void pending.refetch()}>
              <RefreshCw className="mr-1 h-4 w-4" /> Reload bails
            </Button>
          </div>
          {!company ? (
            <p className="text-sm text-muted-foreground">Choose a company to list the bails waiting for despatch.</p>
          ) : pending.isLoading ? (
            <p className="text-sm text-muted-foreground">Loading bails…</p>
          ) : partyCounts.length === 0 ? (
            <p className="text-sm text-muted-foreground">No bails are waiting for despatch on or before this date.</p>
          ) : (
            <div className="flex flex-wrap gap-2">
              {partyCounts.map(([name, count]) => (
                <button
                  key={name}
                  type="button"
                  onClick={() => toggleParty(name)}
                  className={`rounded-full border px-3 py-1 text-sm ${parties.includes(name) ? "border-primary bg-primary text-primary-foreground" : "border-input bg-background"}`}
                >
                  {name} · {count} bail{count === 1 ? "" : "s"}
                </button>
              ))}
            </div>
          )}
        </div>
      )}

      <PhoneOnly className="space-y-3">
        {rows.map((row) => {
          const e = extra(row);
          const on = ticked.has(row.transId);
          return (
            <PhoneStrip key={row.transId} title={row.bailNo}>
              <PhoneField label="Tick" check>
                <input type="checkbox" aria-label={`Tick ${row.bailNo}`} checked={on} onChange={() => toggle(row.transId)} />
              </PhoneField>
              <PhoneField label="Pcs">
                <p className="phone-read">{fmt(row.bailPcs, 0)}</p>
              </PhoneField>
              <PhoneField label="Wt">
                <p className="phone-read">{fmt(row.bailWt)}</p>
              </PhoneField>
              <PhoneField label="Pallet">
                <input className="flex h-10 w-full rounded-md border border-input bg-background px-3 text-sm" inputMode="decimal" value={e.palletWt} onChange={(ev) => patchExtra(row, { palletWt: ev.target.value.replace(/[^\d.]/g, "") })} />
              </PhoneField>
              <PhoneField label="Cover">
                <input className="flex h-10 w-full rounded-md border border-input bg-background px-3 text-sm" inputMode="decimal" value={e.coverWt} onChange={(ev) => patchExtra(row, { coverWt: ev.target.value.replace(/[^\d.]/g, "") })} />
              </PhoneField>
              <PhoneField label="Label" wide>
                <input className="flex h-10 w-full rounded-md border border-input bg-background px-3 text-sm" value={e.printLabel} onChange={(ev) => patchExtra(row, { printLabel: ev.target.value })} />
              </PhoneField>
              <PhoneField label="Colour">
                <input className="flex h-10 w-full rounded-md border border-input bg-background px-3 text-sm" value={e.colour} onChange={(ev) => patchExtra(row, { colour: ev.target.value })} />
              </PhoneField>
            </PhoneStrip>
          );
        })}
      </PhoneOnly>
      <DesktopOnly>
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
            {editing && (
              <tr className="border-t bg-amber-50/70 dark:bg-amber-950/30">
                <td className="px-2 py-1.5 text-xs text-muted-foreground">Edit</td>
                <td className="whitespace-nowrap px-2 py-1.5">{editing.sysdate}</td>
                <td className="whitespace-nowrap px-2 py-1.5">{editing.PartyName}</td>
                <td className="whitespace-nowrap px-2 py-1.5 text-muted-foreground">—</td>
                <td className="whitespace-nowrap px-2 py-1.5">{editing.PONO}</td>
                <td className="whitespace-nowrap px-2 py-1.5 font-medium">{editing.BailNo}</td>
                <td className="px-2 py-1.5 text-right tabular-nums">{fmt(Number(editing.Qty ?? 0), 0)}</td>
                <td className="px-2 py-1.5 text-right tabular-nums">{fmt(Number(editing.Wt ?? 0))}</td>
                <td className="px-2 py-1.5 text-muted-foreground">—</td>
                <td className="px-2 py-1"><input className={cellInput} inputMode="decimal" value={editCover} onChange={(ev) => setEditCover(ev.target.value.replace(/[^\d.]/g, ""))} /></td>
                <td className="px-2 py-1"><input className={cellInput} value={editLabel} onChange={(ev) => setEditLabel(ev.target.value)} /></td>
                <td className="whitespace-nowrap px-2 py-1.5">{colour}</td>
                <td className="px-2 py-1.5 text-muted-foreground">—</td>
              </tr>
            )}
            {rows.length === 0 ? (
              !editing && (
                <tr>
                  <td colSpan={headings.length + 1} className="px-2 py-6 text-center text-muted-foreground">
                    {company ? "Pick a party above to list its bails." : "No bails loaded."}
                  </td>
                </tr>
              )
            ) : (
              rows.map((row) => {
                const e = extra(row);
                const on = ticked.has(row.transId);
                return (
                  <tr key={row.transId} className={`border-t ${on ? "bg-primary/5" : editing ? "bg-sky-50/60 dark:bg-sky-950/20" : ""}`}>
                    <td className="px-2 py-1.5"><input type="checkbox" aria-label={`Tick ${row.bailNo}`} checked={on} onChange={() => toggle(row.transId)} /></td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.sysDate}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.partyName}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.marketingOrdNo}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.buyerOrdNo}</td>
                    <td className="whitespace-nowrap px-2 py-1.5 font-medium">{row.bailNo}</td>
                    <td className="px-2 py-1.5 text-right tabular-nums">{fmt(row.bailPcs, 0)}</td>
                    <td className="px-2 py-1.5 text-right tabular-nums">{fmt(row.bailWt)}</td>
                    <td className="px-2 py-1"><input className={cellInput} inputMode="decimal" value={e.palletWt} onChange={(ev) => patchExtra(row, { palletWt: ev.target.value.replace(/[^\d.]/g, "") })} /></td>
                    <td className="px-2 py-1"><input className={cellInput} inputMode="decimal" value={e.coverWt} onChange={(ev) => patchExtra(row, { coverWt: ev.target.value.replace(/[^\d.]/g, "") })} /></td>
                    <td className="px-2 py-1"><input className={cellInput} value={e.printLabel} onChange={(ev) => patchExtra(row, { printLabel: ev.target.value })} /></td>
                    <td className="px-2 py-1"><input className={cellInput} value={e.colour} onChange={(ev) => patchExtra(row, { colour: ev.target.value })} /></td>
                    <td className="whitespace-nowrap px-2 py-1.5 text-muted-foreground">{row.itemCode || "—"}</td>
                  </tr>
                );
              })
            )}
            {editing && loadedMore && rows.length === 0 && (
              <tr><td colSpan={headings.length + 1} className="px-2 py-4 text-center text-muted-foreground">No more bails are waiting for {editing.PartyName}.</td></tr>
            )}
          </tbody>
        </table>
      </div>
      </DesktopOnly>

      <div className="hidden flex-wrap items-center gap-3 md:flex">
        <Button type="button" variant="outline" onClick={init}><RotateCcw className="mr-1.5 h-4 w-4" /> New</Button>
        {editing ? (
          <>
            <Button type="button" disabled={busy} onClick={update}>
              {busy ? <Loader2 className="mr-1.5 h-4 w-4 animate-spin" /> : <Save className="mr-1.5 h-4 w-4" />} Update
            </Button>
            <Button type="button" variant="destructive" disabled={busy} onClick={remove}><Trash2 className="mr-1.5 h-4 w-4" /> Delete</Button>
            <Button type="button" variant="outline" disabled={busy || loadedMore} onClick={loadBails}><PackagePlus className="mr-1.5 h-4 w-4" /> Load bails</Button>
            <Button type="button" variant="outline" disabled={busy} onClick={() => void run(() => renumberFibcExcise(company, packingList))}><ListOrdered className="mr-1.5 h-4 w-4" /> Re-Number</Button>
          </>
        ) : (
          <Button type="button" disabled={busy || chosen.length === 0} onClick={() => void save()}>
            {busy ? <Loader2 className="mr-1.5 h-4 w-4 animate-spin" /> : <Save className="mr-1.5 h-4 w-4" />}
            Save despatch
          </Button>
        )}
        <div className="ml-auto flex items-center gap-4 text-sm">
          <span>Ticked <strong>{chosen.length}</strong> bail{chosen.length === 1 ? "" : "s"}</span>
          <span>Total pcs <strong className="tabular-nums">{fmt(totalPcs, 0)}</strong></span>
          <span>Total net wt <strong className="tabular-nums">{fmt(totalKg)} kg</strong></span>
        </div>
      </div>
      <div className="app-sticky-actions fixed inset-x-0 z-20 border-t border-border bg-surface/95 p-3 backdrop-blur md:hidden">
        <p className="mb-2 text-center text-sm">Ticked {chosen.length} · {fmt(totalKg)} kg</p>
        {editing ? (
          <Button type="button" className="w-full" disabled={busy} onClick={update}>Update</Button>
        ) : (
          <Button type="button" className="w-full" disabled={busy || chosen.length === 0} onClick={() => void save()}>Save despatch</Button>
        )}
      </div>
      <div className="pb-action md:hidden" aria-hidden />

      <div className="space-y-2">
        <div className="flex flex-wrap items-end gap-2">
          <div className="mr-auto">
            <h2 className="text-lg font-semibold">Saved despatches</h2>
            <p className="text-xs text-muted-foreground">Double-click a row to update or delete it.</p>
          </div>
          <div className="space-y-1.5">
            <Label>Data from</Label>
            <Input type="date" value={dataFrom} max={walkDate()} onChange={(e) => setDataFrom(e.target.value)} className="w-40" />
          </div>
          <Button type="button" variant="outline" disabled={!company} onClick={() => setRecentFrom(dataFrom || undefined)}>Show</Button>
        </div>
        <div className="max-h-80 overflow-auto rounded-md border">
          <table className="w-full text-sm">
            <thead className="sticky top-0 bg-muted text-left">
              <tr>
                {["Date", "Party", "Buyer ord no", "Bail no", "Pcs", "Wt", "Invoice no", "Packing list", "Excise no", "Vehicle", "Receiving company", "Colour", "Container", "Remarks", "User"].map((heading) => (
                  <th key={heading} className="whitespace-nowrap px-2 py-2 font-medium">{heading}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {(recent.data ?? []).length === 0 ? (
                <tr><td colSpan={15} className="px-2 py-6 text-center text-muted-foreground">{company ? (recent.isLoading ? "Loading…" : "No despatches.") : "Choose a company."}</td></tr>
              ) : (
                (recent.data ?? []).map((row) => (
                  <tr
                    key={row.transid}
                    onDoubleClick={() => startEdit(row)}
                    title="Double-click to edit"
                    className={`cursor-pointer border-t hover:bg-muted/50 ${editing?.transid === row.transid ? "bg-amber-50 dark:bg-amber-950/30" : ""}`}
                  >
                    <td className="whitespace-nowrap px-2 py-1.5">{row.sysdate}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.PartyName}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.PONO}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.BailNo}</td>
                    <td className="px-2 py-1.5 text-right tabular-nums">{fmt(Number(row.Qty ?? 0), 0)}</td>
                    <td className="px-2 py-1.5 text-right tabular-nums">{fmt(Number(row.Wt ?? 0))}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.InvNo}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.PACKINGLISTNO}</td>
                    <td className="px-2 py-1.5 text-right tabular-nums">{row.ExciseNo ?? ""}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.vVehicleNo}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.ReceivingCompany}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.Color}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.ContainerNo}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.Remarks}</td>
                    <td className="whitespace-nowrap px-2 py-1.5">{row.LoginName}</td>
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
