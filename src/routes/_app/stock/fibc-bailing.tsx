import { useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { getApiUrl } from "@/lib/api-config";

export const Route = createFileRoute("/_app/stock/fibc-bailing")({
  head: () => ({ meta: [{ title: "FIBC bailing" }] }),
  component: FibcBailingPage,
});

function FibcBailingPage() {
  const [company, setCompany] = useState("ZZ TEST WOVEN PVT LTD");
  const [qty, setQty] = useState("");
  const [bailDate, setBailDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [busy, setBusy] = useState(false);

  async function save() {
    const kg = Number(qty);
    if (!company.trim() || !(kg > 0)) {
      toast.error("Company and a quantity above zero are required.");
      return;
    }
    setBusy(true);
    try {
      const response = await fetch(getApiUrl("/api/warehouse-transfer/fibc-bailing"), {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ companyName: company, qty: kg, bailDate }),
      });
      const data = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error((data as { message?: string }).message || "Bailing failed");
      toast.success((data as { message?: string }).message || "Bailing posted");
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Bailing failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-xl space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">FIBC bailing</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          FrmFIBCBailingEntry. FIG00001 FIBC WIP leaves FIBC Bag Godown and WIP00003, the bag, is produced there.
        </p>
      </div>
      <div className="space-y-1.5"><Label>Company</Label><Input value={company} onChange={(e) => setCompany(e.target.value)} /></div>
      <div className="space-y-1.5"><Label>Date</Label><Input type="date" value={bailDate} onChange={(e) => setBailDate(e.target.value)} /></div>
      <div className="space-y-1.5"><Label>Kilograms</Label><Input value={qty} onChange={(e) => setQty(e.target.value)} /></div>
      <Button type="button" disabled={busy} onClick={() => void save()}>Post bailing</Button>
    </div>
  );
}
