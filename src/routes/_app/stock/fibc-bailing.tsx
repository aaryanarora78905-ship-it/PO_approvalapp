import { useCallback, useEffect, useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { getApiUrl } from "@/lib/api-config";
import { WALK_COMPANY, walkLoadDate } from "@/lib/test-walk";
import { useWalkApply } from "@/lib/test-walk-bus";
import { useAuth } from "@/lib/auth-context";
import { DesktopOnly, PhoneField, PhoneOnly, PhoneStrip } from "@/components/phone-entry";

export const Route = createFileRoute("/_app/stock/fibc-bailing")({
  head: () => ({ meta: [{ title: "FIBC bailing" }] }),
  component: FibcBailingPage,
});

type Order = { orderNo: string; invoices: string[] };
type Party = { name: string; orders: Order[] };
type Line = {
  bailNo: string;
  bailPcs: string;
  bailWt: string;
  palletWt: string;
  avgBagWt: string;
  partyBailNo: string;
};
type Recent = {
  bailNo: string;
  bailPcs: number;
  bailWt: number;
  palletWt: number;
  avgBagWt: number;
  partyBailNo: string;
  partyName: string;
  buyerOrderNo: string;
  marketingOrderNo: string;
  date: string;
  shift: string;
  deptt: string;
  salesReturnNo: string;
  transId: number;
};

const blankLine = (bailNo = ""): Line => ({
  bailNo,
  bailPcs: "",
  bailWt: "",
  palletWt: "",
  avgBagWt: "",
  partyBailNo: "",
});

function nextBailNo(bailNo: string) {
  const match = bailNo.match(/^(.*-)(\d+)$/);
  if (!match) return "";
  return match[1] + String(Number(match[2]) + 1).padStart(match[2].length, "0");
}

function FibcBailingPage() {
  const { user } = useAuth();
  const [company, setCompany] = useState("ZZ TEST WOVEN PVT LTD");
  useWalkApply([29, 125], useCallback(() => {
    void fetch(getApiUrl("/api/test-walk/bail-gate"), { method: "POST" })
      .then(async (response) => {
        const data = await response.json().catch(() => ({}));
        if (!response.ok) throw new Error((data as { message?: string }).message || "Gate was not prepared");
        toast.success((data as { message?: string }).message || "Gate ready");
      })
      .catch((error: unknown) => toast.error(error instanceof Error ? error.message : "Gate was not prepared"));
  }, []));
  useWalkApply([30, 126], useCallback(() => {
    setCompany(WALK_COMPANY);
    setBailDate(walkLoadDate());
    setParty("ZZ Test Buyer");
    setBuyerOrder("ZZ-BO-1");
    setMarketing("ZZ-MKT-1");
    setShift("A");
    setDeptt("FIBC");
    setLines([
      { bailNo: "ZZT-BAIL-01", bailPcs: "10", bailWt: "500", palletWt: "0", avgBagWt: "50", partyBailNo: "" },
      { bailNo: "ZZT-BAIL-02", bailPcs: "10", bailWt: "500", palletWt: "0", avgBagWt: "50", partyBailNo: "" },
    ]);
    setWastage("100");
  }, []));
  const [bailDate, setBailDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [searchDate, setSearchDate] = useState("");
  const [party, setParty] = useState("");
  const [buyerOrder, setBuyerOrder] = useState("");
  const [marketing, setMarketing] = useState("");
  const [shift, setShift] = useState("A");
  const [deptt, setDeptt] = useState("FIBC");
  const [salesReturn, setSalesReturn] = useState("");
  const [invoiceNo, setInvoiceNo] = useState("");
  const [fromCompany, setFromCompany] = useState("");
  const [storeInward, setStoreInward] = useState("");
  const [parties, setParties] = useState<Party[]>([]);
  const [lines, setLines] = useState<Line[]>([blankLine()]);
  const [recent, setRecent] = useState<Recent[]>([]);
  const [wastage, setWastage] = useState("");
  const [wipKg, setWipKg] = useState(0);
  const [busy, setBusy] = useState(false);
  const [editOrder, setEditOrder] = useState("");
  const [editBail, setEditBail] = useState("");
  const [editWeight, setEditWeight] = useState("");
  const [editTransId, setEditTransId] = useState("");
  const [reload, setReload] = useState(0);

  const orders = parties.find((p) => p.name === party)?.orders ?? [];
  const invoices = orders.find((o) => o.orderNo === buyerOrder)?.invoices ?? [];
  const inward = deptt === "Inward";

  useEffect(() => {
    const params = new URLSearchParams({ companyName: company, buyerOrderNo: buyerOrder, partyName: party });
    if (searchDate) params.set("searchDate", searchDate);
    let cancelled = false;
    fetch(getApiUrl(`/api/warehouse-transfer/fibc-bailing/setup?${params}`))
      .then((r) => r.json())
      .then((data) => {
        if (cancelled) return;
        const nextParties = (data.parties ?? []) as Party[];
        setParties(nextParties);
        setRecent((data.recent ?? []) as Recent[]);
        setWipKg(Number(data.wipKg ?? 0));
        setParty((current) => current || nextParties[0]?.name || "");
        setLines((current) =>
          current.length === 1 && !current[0].bailNo && !current[0].bailWt
            ? [blankLine(data.nextBailNo || "")]
            : current,
        );
      })
      .catch(() => {
        if (!cancelled) toast.error("Could not load bailing orders.");
      });
    return () => {
      cancelled = true;
    };
  }, [company, buyerOrder, party, searchDate, reload]);

  useEffect(() => {
    if (!party && parties[0]) setParty(parties[0].name);
  }, [parties, party]);

  useEffect(() => {
    if (orders.length === 0) return;
    if (!orders.some((o) => o.orderNo === buyerOrder)) setBuyerOrder(orders[0].orderNo);
  }, [orders, buyerOrder]);

  useEffect(() => {
    if (invoices.length === 0) return;
    if (!invoices.includes(marketing)) setMarketing(invoices[0]);
  }, [invoices, marketing]);

  function patchLine(index: number, patch: Partial<Line>) {
    setLines((current) => current.map((line, i) => (i === index ? { ...line, ...patch } : line)));
  }

  const bailKg = lines.reduce((sum, line) => sum + Number(line.bailWt || 0), 0);

  /** Refuses a keystroke that would take more out of FIBC WIP than is on hand. */
  function fitsWip(value: string, room: number) {
    if (!/^\d*\.?\d*$/.test(value)) return false;
    if (inward || Number(value || 0) <= room + 0.0005) return true;
    toast.error(`Only ${Math.max(0, room).toFixed(3)} kg of FIBC WIP is left for this.`, { id: "fibc-wip-limit" });
    return false;
  }

  async function postChange(path: string, body: object) {
    try {
      const response = await fetch(getApiUrl(path), {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(body),
      });
      const data = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error((data as { message?: string }).message || "Update failed");
      toast.success((data as { message?: string }).message || "updated succesfully");
      setReload((current) => current + 1);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Update failed");
    }
  }

  async function save() {
    const payloadLines = lines.filter((line) => line.bailWt || line.bailPcs || line.bailNo);
    if (!company.trim() || !party || !buyerOrder || (!inward && !marketing) || payloadLines.length === 0) {
      toast.error("Company, party, buyer order, marketing order, and a bail line are required.");
      return;
    }
    if (!inward && bailKg + Number(wastage || 0) > wipKg + 0.0005) {
      toast.error(`FIBC WIP has ${wipKg.toFixed(3)} kg. Bails and wastage need ${(bailKg + Number(wastage || 0)).toFixed(3)} kg.`);
      return;
    }
    setBusy(true);
    try {
      const response = await fetch(getApiUrl("/api/warehouse-transfer/fibc-bailing"), {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          companyName: company,
          bailDate,
          partyName: party,
          buyerOrderNo: buyerOrder,
          marketingOrderNo: marketing,
          shift,
          deptt,
          username: user?.username ?? "tester",
          salesReturnNo: salesReturn,
          invoiceNo,
          fromCompany,
          storeInwardNo: storeInward,
          wastageKg: inward ? 0 : Number(wastage || 0),
          lines: payloadLines.map((line) => ({
            bailNo: line.bailNo,
            bailPcs: Number(line.bailPcs),
            bailWt: Number(line.bailWt),
            palletWt: Number(line.palletWt || 0),
            avgBagWt: Number(line.avgBagWt || 0),
            partyBailNo: line.partyBailNo,
          })),
        }),
      });
      const data = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error((data as { message?: string }).message || "Bailing failed");
      toast.success((data as { message?: string }).message || "Bailing posted");
      setLines([blankLine()]);
      setWastage("");
      setParty("");
      setBuyerOrder("");
      setMarketing("");
      setSalesReturn("");
      setInvoiceNo("");
      setFromCompany("");
      setStoreInward("");
      setReload((current) => current + 1);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Bailing failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-6xl space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">FIBC bailing</h1>
        <p className="phone-hide-help mt-1 text-sm text-muted-foreground">
          Bail weight and wastage both leave FIBC WIP. Bags stay in FIBC Bag Godown. Wastage goes to Wastage Godown.
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        <div className="space-y-1.5"><Label>Company name</Label><Input value={company} onChange={(e) => setCompany(e.target.value)} /></div>
        <div className="space-y-1.5"><Label>Date</Label><Input type="date" value={bailDate} onChange={(e) => setBailDate(e.target.value)} /></div>
        <div className="space-y-1.5">
          <Label>Deptt</Label>
          <select className="flex h-9 w-full rounded-md border border-input bg-transparent px-3 text-sm" value={deptt} onChange={(e) => setDeptt(e.target.value)}>
            <option>FIBC</option>
            <option>Fusion</option>
            <option>Inward</option>
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Party name</Label>
          <select className="flex h-9 w-full rounded-md border border-input bg-transparent px-3 text-sm" value={party} onChange={(e) => setParty(e.target.value)}>
            {parties.map((item) => <option key={item.name}>{item.name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Buyer order no.</Label>
          <select className="flex h-9 w-full rounded-md border border-input bg-transparent px-3 text-sm" value={buyerOrder} onChange={(e) => setBuyerOrder(e.target.value)}>
            {orders.map((item) => <option key={item.orderNo}>{item.orderNo}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Marketing order no.</Label>
          <select className="flex h-9 w-full rounded-md border border-input bg-transparent px-3 text-sm" value={marketing} onChange={(e) => setMarketing(e.target.value)}>
            {invoices.map((item) => <option key={item}>{item}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Shift</Label>
          <select className="flex h-9 w-full rounded-md border border-input bg-transparent px-3 text-sm" value={shift} onChange={(e) => setShift(e.target.value)}>
            <option>A</option>
            <option>B</option>
          </select>
        </div>
        <div className="space-y-1.5"><Label>Sales return</Label><Input value={salesReturn} onChange={(e) => setSalesReturn(e.target.value)} /></div>
      </div>
      {inward && (
        <div className="grid gap-3 sm:grid-cols-3">
          <div className="space-y-1.5"><Label>Invoice no.</Label><Input value={invoiceNo} onChange={(e) => setInvoiceNo(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>From company</Label><Input value={fromCompany} onChange={(e) => setFromCompany(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>MRN / store inward no.</Label><Input value={storeInward} onChange={(e) => setStoreInward(e.target.value)} /></div>
        </div>
      )}
      <PhoneOnly className="space-y-3">
        {lines.map((line, index) => (
          <PhoneStrip key={index} title={line.bailNo || `Bail ${index + 1}`}>
            <PhoneField label="Bail no.">
              <Input value={line.bailNo} onChange={(e) => patchLine(index, { bailNo: e.target.value })} />
            </PhoneField>
            <PhoneField label="Bail pcs">
              <Input value={line.bailPcs} onChange={(e) => patchLine(index, { bailPcs: e.target.value })} />
            </PhoneField>
            <PhoneField label="Bail wt">
              <Input inputMode="decimal" value={line.bailWt} onChange={(e) => { if (fitsWip(e.target.value, wipKg - (bailKg - Number(line.bailWt || 0)) - Number(wastage || 0))) patchLine(index, { bailWt: e.target.value }); }} />
            </PhoneField>
            <PhoneField label="Pallet wt">
              <Input value={line.palletWt} onChange={(e) => patchLine(index, { palletWt: e.target.value })} />
            </PhoneField>
            <PhoneField label="Avg bag wt">
              <Input value={line.avgBagWt} onChange={(e) => patchLine(index, { avgBagWt: e.target.value })} />
            </PhoneField>
            <PhoneField label="Party bail no">
              <Input value={line.partyBailNo} onChange={(e) => patchLine(index, { partyBailNo: e.target.value })} />
            </PhoneField>
          </PhoneStrip>
        ))}
      </PhoneOnly>
      <DesktopOnly>
      <div className="overflow-x-auto rounded-md border">
        <table className="w-full text-sm">
          <thead className="bg-muted/40 text-left">
            <tr>
              {["Bail no.", "Bail pcs", "Bail wt", "Pallet wt", "Avg bag wt", "Party bail no"].map((heading) => (
                <th key={heading} className="px-2 py-2 font-medium">{heading}</th>
              ))}
            </tr>
          </thead>
          <tbody>
            {lines.map((line, index) => (
              <tr key={index} className="border-t">
                <td className="p-1"><Input value={line.bailNo} onChange={(e) => patchLine(index, { bailNo: e.target.value })} /></td>
                <td className="p-1"><Input value={line.bailPcs} onChange={(e) => patchLine(index, { bailPcs: e.target.value })} /></td>
                <td className="p-1"><Input inputMode="decimal" value={line.bailWt} onChange={(e) => { if (fitsWip(e.target.value, wipKg - (bailKg - Number(line.bailWt || 0)) - Number(wastage || 0))) patchLine(index, { bailWt: e.target.value }); }} /></td>
                <td className="p-1"><Input value={line.palletWt} onChange={(e) => patchLine(index, { palletWt: e.target.value })} /></td>
                <td className="p-1"><Input value={line.avgBagWt} onChange={(e) => patchLine(index, { avgBagWt: e.target.value })} /></td>
                <td className="p-1"><Input value={line.partyBailNo} onChange={(e) => patchLine(index, { partyBailNo: e.target.value })} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      </DesktopOnly>
      {!inward && (
        <div className="grid gap-3 rounded-md border p-3 sm:grid-cols-2 lg:grid-cols-5">
          <div className="space-y-1.5">
            <Label>FIBC WIP on hand</Label>
            <Input value={wipKg.toFixed(3)} readOnly />
          </div>
          <div className="space-y-1.5">
            <Label>Bail consumption</Label>
            <Input value={lines.reduce((sum, line) => sum + Number(line.bailWt || 0), 0).toFixed(3)} readOnly />
          </div>
          <div className="space-y-1.5">
            <Label>Wastage</Label>
            <Input inputMode="decimal" value={wastage} onChange={(e) => { if (fitsWip(e.target.value, wipKg - bailKg)) setWastage(e.target.value); }} />
          </div>
          <div className="space-y-1.5">
            <Label>Total WIP leaving</Label>
            <Input value={(lines.reduce((sum, line) => sum + Number(line.bailWt || 0), 0) + Number(wastage || 0)).toFixed(3)} readOnly />
          </div>
          <div className="space-y-1.5">
            <Label>WIP left</Label>
            <Input value={(wipKg - lines.reduce((sum, line) => sum + Number(line.bailWt || 0), 0) - Number(wastage || 0)).toFixed(3)} readOnly />
          </div>
        </div>
      )}
      <div className="hidden flex-wrap gap-2 md:flex">
        <Button type="button" variant="outline" onClick={() => setLines((current) => [...current, blankLine(nextBailNo(current[current.length - 1]?.bailNo || ""))])}>Add bail</Button>
        <Button type="button" disabled={busy} onClick={() => void save()}>Post bailing</Button>
        <a className="inline-flex h-9 items-center rounded-md border px-3 text-sm" href={getApiUrl("/api/warehouse-transfer/fibc-bailing/template")}>Download template</a>
        <label className="inline-flex h-9 cursor-pointer items-center rounded-md border px-3 text-sm">
          Import data
          <input
            className="hidden"
            type="file"
            accept=".xlsx,.xls"
            onChange={(event) => {
              const file = event.target.files?.[0];
              event.target.value = "";
              if (!file) return;
              if (!inward) {
                toast.error("Desktop imports a file only when Deptt is Inward.");
                return;
              }
              const body = new FormData();
              body.append("file", file);
              void fetch(getApiUrl("/api/warehouse-transfer/fibc-bailing/import"), { method: "POST", body })
                .then(async (response) => {
                  const data = await response.json().catch(() => ({}));
                  if (!response.ok) throw new Error((data as { message?: string }).message || "Problem With Import Data");
                  const imported = ((data as { lines?: Array<Record<string, string | number>> }).lines ?? []);
                  if (imported.length === 0) throw new Error("Problem With Import Data");
                  const first = imported[0];
                  if (first.partyName) setParty(String(first.partyName));
                  if (first.buyerOrderNo) setBuyerOrder(String(first.buyerOrderNo));
                  if (first.marketingOrderNo) setMarketing(String(first.marketingOrderNo));
                  if (first.shift) setShift(String(first.shift));
                  if (first.invoiceNo) setInvoiceNo(String(first.invoiceNo));
                  if (first.fromCompany) setFromCompany(String(first.fromCompany));
                  setLines(imported.map((line) => ({
                    bailNo: String(line.bailNo ?? ""),
                    bailPcs: String(line.bailPcs ?? ""),
                    bailWt: String(line.bailWt ?? ""),
                    palletWt: String(line.palletWt ?? ""),
                    avgBagWt: String(line.avgBagWt ?? ""),
                    partyBailNo: String(line.partyBailNo ?? ""),
                  })));
                  toast.success("Data imported into the grid. Post bailing to save it.");
                })
                .catch((error: unknown) => toast.error(error instanceof Error ? error.message : "Problem With Import Data"));
            }}
          />
        </label>
      </div>
      <div className="app-sticky-actions fixed inset-x-0 z-20 border-t border-border bg-surface/95 p-3 backdrop-blur md:hidden">
        <div className="flex gap-2">
          <Button type="button" variant="outline" className="flex-1" onClick={() => setLines((current) => [...current, blankLine(nextBailNo(current[current.length - 1]?.bailNo || ""))])}>Add bail</Button>
          <Button type="button" className="flex-1" disabled={busy} onClick={() => void save()}>Post bailing</Button>
        </div>
      </div>
      <div className="pb-action md:hidden" aria-hidden />
      <div className="grid gap-3 rounded-md border p-3 sm:grid-cols-4">
        <div className="space-y-1.5 sm:col-span-4"><p className="text-sm font-medium">Change a saved bail</p></div>
        <div className="space-y-1.5"><Label>Buyer order no.</Label><Input value={editOrder} onChange={(e) => setEditOrder(e.target.value)} /></div>
        <div className="space-y-1.5"><Label>Bail no.</Label><Input value={editBail} onChange={(e) => setEditBail(e.target.value)} /></div>
        <div className="space-y-1.5"><Label>Bail wt</Label><Input value={editWeight} onChange={(e) => setEditWeight(e.target.value)} /></div>
        <div className="flex items-end"><Button type="button" variant="outline" onClick={() => void postChange("/api/warehouse-transfer/fibc-bailing/change-weight", { companyName: company, buyerOrderNo: editOrder, bailNo: editBail, bailWt: Number(editWeight) })}>Change Bail Wt</Button></div>
        <div className="space-y-1.5"><Label>Trans id</Label><Input value={editTransId} onChange={(e) => setEditTransId(e.target.value)} /></div>
        <div className="flex items-end sm:col-span-3"><Button type="button" variant="outline" onClick={() => void postChange("/api/warehouse-transfer/fibc-bailing/change-number", { companyName: company, transId: Number(editTransId), bailNo: editBail })}>Change Bail No</Button></div>
      </div>
      <div className="space-y-2">
        <div className="flex items-end gap-3">
          <div className="space-y-1.5">
            <Label>Search data</Label>
            <Input type="date" value={searchDate} onChange={(e) => setSearchDate(e.target.value)} />
          </div>
        </div>
        <div className="overflow-x-auto rounded-md border">
          <table className="w-full text-sm">
            <thead className="bg-muted/40 text-left">
              <tr>
                {["Date", "Trans id", "Bail no.", "Pcs", "Weight", "Pallet", "Party", "Buyer order", "Marketing order", "Shift"].map((heading) => (
                  <th key={heading} className="px-2 py-2 font-medium">{heading}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {recent.length === 0 && <tr><td className="px-2 py-3 text-muted-foreground" colSpan={10}>No bails for this order yet.</td></tr>}
              {recent.map((row) => (
                <tr
                  key={`${row.transId}-${row.bailNo}`}
                  className="cursor-pointer border-t"
                  onClick={() => {
                    setEditOrder(row.buyerOrderNo);
                    setEditBail(row.bailNo);
                    setEditWeight(String(row.bailWt));
                    setEditTransId(String(row.transId));
                  }}
                >
                  <td className="px-2 py-2">{row.date}</td>
                  <td className="px-2 py-2">{row.transId}</td>
                  <td className="px-2 py-2">{row.bailNo}</td>
                  <td className="px-2 py-2">{row.bailPcs}</td>
                  <td className="px-2 py-2">{row.bailWt}</td>
                  <td className="px-2 py-2">{row.palletWt}</td>
                  <td className="px-2 py-2">{row.partyName}</td>
                  <td className="px-2 py-2">{row.buyerOrderNo}</td>
                  <td className="px-2 py-2">{row.marketingOrderNo}</td>
                  <td className="px-2 py-2">{row.shift}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}
