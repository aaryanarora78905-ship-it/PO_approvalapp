import { useState } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { adjustPackingList, moveBagToDespatch } from "@/lib/invoice-rule-api";

export function PackingListRulePage({
  title,
  blurb,
}: {
  title: string;
  blurb: string;
}) {
  const [company, setCompany] = useState("");
  const [list, setList] = useState("");
  const [busy, setBusy] = useState(false);

  async function run(remove: boolean) {
    if (!company.trim() || !list.trim()) {
      toast.error("Company and packing list are required.");
      return;
    }
    setBusy(true);
    try {
      const result = await adjustPackingList(company.trim(), list.trim(), remove);
      toast.success(result.message);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-xl space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
        <p className="mt-1 text-sm text-muted-foreground">{blurb}</p>
      </div>
      <div className="space-y-3 rounded-xl border border-border bg-card p-4">
        <div className="space-y-1.5">
          <Label>Company</Label>
          <Input value={company} onChange={(e) => setCompany(e.target.value)} className="bg-background" />
        </div>
        <div className="space-y-1.5">
          <Label>Packing list</Label>
          <Input value={list} onChange={(e) => setList(e.target.value)} className="bg-background" placeholder="One number, or several separated by commas" />
        </div>
        <div className="flex flex-wrap gap-2">
          <Button type="button" disabled={busy} onClick={() => void run(true)}>
            Take off Despatch
          </Button>
          <Button type="button" variant="outline" disabled={busy} onClick={() => void run(false)}>
            Put back on Despatch
          </Button>
        </div>
      </div>
    </div>
  );
}

export function BagDespatchPage({
  title,
  fromGodown,
  blurb,
}: {
  title: string;
  fromGodown: string;
  blurb: string;
}) {
  const [company, setCompany] = useState("");
  const [item, setItem] = useState("");
  const [kg, setKg] = useState("");
  const [busy, setBusy] = useState(false);

  async function run() {
    const weight = Number(kg);
    if (!company.trim() || !item.trim() || !Number.isFinite(weight) || weight <= 0) {
      toast.error("Company, bag item and kilograms are required.");
      return;
    }
    setBusy(true);
    try {
      const result = await moveBagToDespatch(company.trim(), fromGodown, item.trim(), weight);
      toast.success(result.message);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-xl space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
        <p className="mt-1 text-sm text-muted-foreground">{blurb}</p>
      </div>
      <div className="space-y-3 rounded-xl border border-border bg-card p-4">
        <div className="space-y-1.5">
          <Label>Company</Label>
          <Input value={company} onChange={(e) => setCompany(e.target.value)} className="bg-background" />
        </div>
        <div className="space-y-1.5">
          <Label>Bag item code</Label>
          <Input value={item} onChange={(e) => setItem(e.target.value)} className="bg-background" />
        </div>
        <div className="space-y-1.5">
          <Label>Kilograms</Label>
          <Input value={kg} onChange={(e) => setKg(e.target.value)} className="bg-background" inputMode="decimal" />
        </div>
        <Button type="button" disabled={busy} onClick={() => void run()}>
          Move onto Despatch
        </Button>
      </div>
    </div>
  );
}
