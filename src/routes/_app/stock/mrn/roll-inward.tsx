import { useState } from "react";
import { createFileRoute, Link } from "@tanstack/react-router";
import { ArrowLeft } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { listMrnDespatchRolls, type MrnInternalRollRow } from "@/lib/mrn-api";

export const Route = createFileRoute("/_app/stock/mrn/roll-inward")({
  head: () => ({ meta: [{ title: "Roll Inwards Internal" }] }),
  component: RollInwardPage,
});

function RollInwardPage() {
  const [company, setCompany] = useState("ZZ TEST WOVEN PVT LTD");
  const [billNo, setBillNo] = useState("");
  const [itemCode, setItemCode] = useState("WIPTEST01");
  const [loomType, setLoomType] = useState("Loom");
  const [rows, setRows] = useState<MrnInternalRollRow[] | null>(null);
  const [busy, setBusy] = useState(false);

  async function load() {
    setBusy(true);
    try {
      const list = await listMrnDespatchRolls(company, billNo, itemCode, loomType);
      setRows(list);
      if (list.length === 0) toast.message("No despatch rolls for that bill.");
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-3xl space-y-4">
      <Link to="/stock/mrn" className="inline-flex items-center gap-1 text-sm text-muted-foreground">
        <ArrowLeft className="h-4 w-4" /> MRN hub
      </Link>
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Roll Inwards Internal</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          FrmRollInwardsInternal, from the production project. This screen always lists despatch rolls for an internal vendor. It does not open the outside-roll grid. That grid is on the MRN when the party is not in InternalVendor.
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-2">
        <div className="space-y-1.5">
          <Label>Receiving company</Label>
          <Input value={company} onChange={(e) => setCompany(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>Bill / invoice number</Label>
          <Input value={billNo} onChange={(e) => setBillNo(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>Item code</Label>
          <Input value={itemCode} onChange={(e) => setItemCode(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>Loom type</Label>
          <select className="flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm" value={loomType} onChange={(e) => setLoomType(e.target.value)}>
            <option value="Loom">Loom</option>
            <option value="NeedleLoom">Needle loom</option>
          </select>
        </div>
      </div>
      <Button type="button" disabled={busy} onClick={load}>Show rolls</Button>
      {rows && (
        <ul className="space-y-1 text-sm">
          {rows.map((row) => (
            <li key={row.transId}>{row.rollNo} — {row.netWt} kg — {row.invNo}</li>
          ))}
        </ul>
      )}
    </div>
  );
}
