import { useState } from "react";
import { createFileRoute, Link } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { getMrnCompanies, getMrnLookups, listMrnDespatchRolls, type MrnInternalRollRow } from "@/lib/mrn-api";

export const Route = createFileRoute("/_app/stock/mrn/roll-inward")({
  head: () => ({ meta: [{ title: "Roll Inwards Internal" }] }),
  component: RollInwardPage,
});

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm";

function RollInwardPage() {
  const today = new Date().toISOString().slice(0, 10);
  const [company, setCompany] = useState("");
  const [party, setParty] = useState("");
  const [receiptDate, setReceiptDate] = useState(today);
  const [loomType, setLoomType] = useState("Loom");
  const [invFrom, setInvFrom] = useState(today);
  const [invTo, setInvTo] = useState(today);
  const [mrnQty, setMrnQty] = useState("");
  const [mrnNo, setMrnNo] = useState("");
  const [itemCode, setItemCode] = useState("");
  const [billNo, setBillNo] = useState("");
  const [rows, setRows] = useState<(MrnInternalRollRow & { ticked: boolean })[] | null>(null);
  const [busy, setBusy] = useState(false);
  const companiesQuery = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies });
  const lookupsQuery = useQuery({
    queryKey: ["mrn-lookups", company],
    queryFn: () => getMrnLookups(company),
    enabled: company.length > 0,
  });

  async function load() {
    setBusy(true);
    try {
      const list = await listMrnDespatchRolls(company, billNo || mrnNo, itemCode, loomType);
      setRows(list.map((row) => ({ ...row, ticked: false })));
      if (list.length === 0) toast.message("No despatch rolls for that bill.");
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  const tickedKg = (rows ?? []).filter((row) => row.ticked).reduce((sum, row) => sum + row.netWt, 0);
  const items = lookupsQuery.data?.items ?? [];

  return (
    <div className="mx-auto max-w-5xl space-y-4">
      <Link to="/stock/mrn" className="inline-flex items-center gap-1 text-sm text-muted-foreground">
        <ArrowLeft className="h-4 w-4" /> MRN hub
      </Link>
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Roll Inwards Internal</h1>
        <p className="mt-1 text-sm text-muted-foreground">FrmRollInwardsInternal. Load the packing list, then tick the despatch rolls.</p>
      </div>
      <div className="grid gap-3 rounded-lg border border-border p-4 sm:grid-cols-3">
        <div className="space-y-1.5">
          <Label>Company Name</Label>
          <select className={fieldClass} value={company} onChange={(e) => { setCompany(e.target.value); setParty(""); setItemCode(""); }}>
            <option value="">Choose company</option>
            {(companiesQuery.data ?? []).map((name) => <option key={name} value={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>From Party Name</Label>
          <select className={fieldClass} value={party} onChange={(e) => setParty(e.target.value)}>
            <option value="">Choose party</option>
            {(lookupsQuery.data?.vendors ?? []).map((v) => <option key={v.firmName} value={v.firmName}>{v.firmName}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Receipt Date</Label>
          <Input type="date" value={receiptDate} onChange={(e) => setReceiptDate(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>Loom Type</Label>
          <select className={fieldClass} value={loomType} onChange={(e) => setLoomType(e.target.value)}>
            <option value="Loom">Loom</option>
            <option value="NeedleLoom">Needle loom</option>
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Inv Date</Label>
          <Input type="date" value={invFrom} onChange={(e) => setInvFrom(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>To</Label>
          <Input type="date" value={invTo} onChange={(e) => setInvTo(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>MRN No.</Label>
          <Input value={mrnNo} onChange={(e) => setMrnNo(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>Bill / invoice number</Label>
          <Input value={billNo} onChange={(e) => setBillNo(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>MRN Qty</Label>
          <Input value={mrnQty} onChange={(e) => setMrnQty(e.target.value)} />
        </div>
        <div className="space-y-1.5 sm:col-span-2">
          <Label>Select Item</Label>
          <select className={fieldClass} value={itemCode} onChange={(e) => setItemCode(e.target.value)}>
            <option value="">Choose item</option>
            {items.map((item) => <option key={item.itemCode} value={item.itemCode}>{item.itemCode} · {item.itemName}</option>)}
          </select>
        </div>
      </div>
      <div className="flex flex-wrap gap-2">
        <Button type="button" disabled={busy || !company || !itemCode} onClick={() => void load()}>Load Packing List</Button>
        <Button type="button" variant="outline" disabled={!rows?.length} onClick={() => setRows((current) => current?.map((row) => ({ ...row, ticked: true })) ?? null)}>Select/Check Rolls</Button>
        <Button type="button" variant="outline" disabled={!rows} onClick={() => toast.message(`Ticked ${Math.round(tickedKg * 1000) / 1000} kg. MRN qty ${mrnQty || "0"}.`)}>OK</Button>
      </div>
      {rows && (
        <div className="overflow-x-auto rounded-lg border border-border">
          <table className="w-full text-sm">
            <thead>
              <tr className="text-left text-xs text-muted-foreground">
                <th className="px-2 py-2">Tick</th>
                <th className="px-2 py-2">Roll No</th>
                <th className="px-2 py-2">Net kg</th>
                <th className="px-2 py-2">Quality</th>
                <th className="px-2 py-2">Inv No</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((row, index) => (
                <tr key={row.transId}>
                  <td className="px-2 py-1">
                    <input type="checkbox" checked={row.ticked} onChange={(e) => setRows((current) => current?.map((item, i) => i === index ? { ...item, ticked: e.target.checked } : item) ?? null)} />
                  </td>
                  <td className="px-2 py-1">{row.rollNo}</td>
                  <td className="px-2 py-1">{row.netWt}</td>
                  <td className="px-2 py-1">{row.quality}</td>
                  <td className="px-2 py-1">{row.invNo}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
