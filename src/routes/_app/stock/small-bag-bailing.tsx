import { useEffect, useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { getApiUrl } from "@/lib/api-config";
import { useAuth } from "@/lib/auth-context";

export const Route = createFileRoute("/_app/stock/small-bag-bailing")({
  head: () => ({ meta: [{ title: "Small bag bailing" }] }),
  component: SmallBagBailingPage,
});

type Order = { orderNo: string; invoices: string[] };
type Party = { name: string; orders: Order[] };
type Line = {
  bailNo: string;
  bailPcs: string;
  bailWt: string;
  palletWt: string;
  avgBagWt: string;
};
type Recent = {
  bailNo: string;
  bailPcs: number;
  bailWt: number;
  palletWt: number;
  partyName: string;
  buyerOrderNo: string;
  marketingOrderNo: string;
  date: string;
  shift: string;
  transId: number;
  fgItemCode: string;
};

const blankLine = (bailNo = ""): Line => ({
  bailNo,
  bailPcs: "",
  bailWt: "",
  palletWt: "",
  avgBagWt: "",
});

function nextBailNo(bailNo: string) {
  const match = bailNo.match(/^(.*-)(\d+)$/);
  if (!match) return "";
  return match[1] + String(Number(match[2]) + 1).padStart(match[2].length, "0");
}

function SmallBagBailingPage() {
  const { user } = useAuth();
  const [company, setCompany] = useState("ZZ TEST WOVEN PVT LTD");
  const [bailDate, setBailDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [searchDate, setSearchDate] = useState("");
  const [party, setParty] = useState("");
  const [buyerOrder, setBuyerOrder] = useState("");
  const [marketing, setMarketing] = useState("");
  const [shift, setShift] = useState("A");
  const [parties, setParties] = useState<Party[]>([]);
  const [lines, setLines] = useState<Line[]>([blankLine()]);
  const [recent, setRecent] = useState<Recent[]>([]);
  const [wastage, setWastage] = useState("");
  const [wipKg, setWipKg] = useState(0);
  const [fgItemCode, setFgItemCode] = useState("");
  const [fgItemName, setFgItemName] = useState("");
  const [busy, setBusy] = useState(false);
  const [reload, setReload] = useState(0);

  const orders = parties.find((p) => p.name === party)?.orders ?? [];
  const invoices = orders.find((o) => o.orderNo === buyerOrder)?.invoices ?? [];
  const bailKg = lines.reduce((sum, line) => sum + Number(line.bailWt || 0), 0);

  useEffect(() => {
    const params = new URLSearchParams({ companyName: company, buyerOrderNo: buyerOrder, partyName: party });
    if (searchDate) params.set("searchDate", searchDate);
    let cancelled = false;
    fetch(getApiUrl(`/api/warehouse-transfer/small-bag-bailing/setup?${params}`))
      .then((r) => r.json())
      .then((data) => {
        if (cancelled) return;
        const nextParties = (data.parties ?? []) as Party[];
        setParties(nextParties);
        setRecent((data.recent ?? []) as Recent[]);
        setWipKg(Number(data.wipKg ?? 0));
        setFgItemCode(String(data.fgItemCode ?? ""));
        setFgItemName(String(data.fgItemName ?? ""));
        setParty((current) => current || nextParties[0]?.name || "");
        setLines((current) =>
          current.length === 1 && !current[0].bailNo && !current[0].bailWt
            ? [blankLine(data.nextBailNo || "")]
            : current,
        );
      })
      .catch(() => {
        if (!cancelled) toast.error("Could not load small bag bailing orders.");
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

  function fitsWip(value: string, room: number) {
    if (!/^\d*\.?\d*$/.test(value)) return false;
    if (Number(value || 0) <= room + 0.0005) return true;
    toast.error(`Only ${Math.max(0, room).toFixed(3)} kg of Small Bags WIP is left for this.`, { id: "small-bag-wip-limit" });
    return false;
  }

  async function save() {
    const payloadLines = lines.filter((line) => line.bailWt || line.bailPcs || line.bailNo);
    if (!company.trim() || !party || !buyerOrder || !marketing || payloadLines.length === 0) {
      toast.error("Company, party, buyer order, marketing order, and a bail line are required.");
      return;
    }
    if (bailKg + Number(wastage || 0) > wipKg + 0.0005) {
      toast.error(`Small Bags WIP has ${wipKg.toFixed(3)} kg. Bails and wastage need ${(bailKg + Number(wastage || 0)).toFixed(3)} kg.`);
      return;
    }
    setBusy(true);
    try {
      const response = await fetch(getApiUrl("/api/warehouse-transfer/small-bag-bailing"), {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          companyName: company,
          bailDate,
          partyName: party,
          buyerOrderNo: buyerOrder,
          marketingOrderNo: marketing,
          shift,
          username: user?.username ?? "tester",
          fgItemCode,
          wastageKg: Number(wastage || 0),
          lines: payloadLines.map((line) => ({
            bailNo: line.bailNo,
            bailPcs: Number(line.bailPcs),
            bailWt: Number(line.bailWt),
            palletWt: Number(line.palletWt || 0),
            avgBagWt: Number(line.avgBagWt || 0),
          })),
        }),
      });
      const data = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error((data as { message?: string }).message || "Bailing failed");
      toast.success((data as { message?: string }).message || "Bailing posted");
      setLines([blankLine()]);
      setWastage("");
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
        <h1 className="text-2xl font-semibold tracking-tight">Small bag bailing</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          Bail weight and wastage both leave Small Bags WIP. Bags stay in Small Bag Godown. Wastage goes to Wastage Godown.
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        <div className="space-y-1.5"><Label>Company name</Label><Input value={company} onChange={(e) => setCompany(e.target.value)} /></div>
        <div className="space-y-1.5"><Label>Date</Label><Input type="date" value={bailDate} onChange={(e) => setBailDate(e.target.value)} /></div>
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
        <div className="space-y-1.5">
          <Label>Bag item</Label>
          <Input value={fgItemCode ? `${fgItemCode} ${fgItemName}`.trim() : ""} readOnly />
        </div>
      </div>
      <div className="overflow-x-auto rounded-md border">
        <table className="w-full text-sm">
          <thead className="bg-muted/40 text-left">
            <tr>
              {["Bail no.", "Bail pcs", "Bail wt", "Pallet wt", "Avg bag wt"].map((heading) => (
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
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="grid gap-3 rounded-md border p-3 sm:grid-cols-2 lg:grid-cols-5">
        <div className="space-y-1.5">
          <Label>Small Bags WIP on hand</Label>
          <Input value={wipKg.toFixed(3)} readOnly />
        </div>
        <div className="space-y-1.5">
          <Label>Bail consumption</Label>
          <Input value={bailKg.toFixed(3)} readOnly />
        </div>
        <div className="space-y-1.5">
          <Label>Wastage</Label>
          <Input inputMode="decimal" value={wastage} onChange={(e) => { if (fitsWip(e.target.value, wipKg - bailKg)) setWastage(e.target.value); }} />
        </div>
        <div className="space-y-1.5">
          <Label>Total WIP leaving</Label>
          <Input value={(bailKg + Number(wastage || 0)).toFixed(3)} readOnly />
        </div>
        <div className="space-y-1.5">
          <Label>WIP left</Label>
          <Input value={(wipKg - bailKg - Number(wastage || 0)).toFixed(3)} readOnly />
        </div>
      </div>
      <div className="flex flex-wrap gap-2">
        <Button type="button" variant="outline" onClick={() => setLines((current) => [...current, blankLine(nextBailNo(current[current.length - 1]?.bailNo || ""))])}>Add bail</Button>
        <Button type="button" disabled={busy} onClick={() => void save()}>Post bailing</Button>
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
                {["Date", "Trans id", "Bail no.", "Pcs", "Weight", "Pallet", "Party", "Buyer order", "Marketing order", "Bag item"].map((heading) => (
                  <th key={heading} className="px-2 py-2 font-medium">{heading}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {recent.length === 0 && <tr><td className="px-2 py-3 text-muted-foreground" colSpan={10}>No bails for this order yet.</td></tr>}
              {recent.map((row) => (
                <tr key={`${row.transId}-${row.bailNo}`} className="border-t">
                  <td className="px-2 py-2">{row.date}</td>
                  <td className="px-2 py-2">{row.transId}</td>
                  <td className="px-2 py-2">{row.bailNo}</td>
                  <td className="px-2 py-2">{row.bailPcs}</td>
                  <td className="px-2 py-2">{row.bailWt}</td>
                  <td className="px-2 py-2">{row.palletWt}</td>
                  <td className="px-2 py-2">{row.partyName}</td>
                  <td className="px-2 py-2">{row.buyerOrderNo}</td>
                  <td className="px-2 py-2">{row.marketingOrderNo}</td>
                  <td className="px-2 py-2">{row.fgItemCode}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}
