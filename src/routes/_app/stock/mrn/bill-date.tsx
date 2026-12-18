import { useState } from "react";
import { createFileRoute, Link } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { changeMrnBillDate, getMrnCompanies } from "@/lib/mrn-api";

export const Route = createFileRoute("/_app/stock/mrn/bill-date")({
  head: () => ({ meta: [{ title: "Store Inwards Bill Date Change" }] }),
  component: BillDatePage,
});

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm";

function BillDatePage() {
  const [company, setCompany] = useState("");
  const [srNo, setSrNo] = useState("");
  const [billDate, setBillDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [busy, setBusy] = useState(false);
  const companiesQuery = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies });

  async function save() {
    setBusy(true);
    try {
      toast.success(await changeMrnBillDate(srNo, company, billDate));
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-xl space-y-4">
      <Link to="/stock/mrn" className="inline-flex items-center gap-1 text-sm text-muted-foreground">
        <ArrowLeft className="h-4 w-4" /> MRN hub
      </Link>
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Store Inwards Bill Date Change</h1>
        <p className="mt-1 text-sm text-muted-foreground">FrmStoreInwardsBillDateChange. Changes the bill date on an inward that is already saved.</p>
      </div>
      <div className="space-y-1.5">
        <Label>Company</Label>
        <select className={fieldClass} value={company} onChange={(e) => setCompany(e.target.value)}>
          <option value="">Choose company</option>
          {(companiesQuery.data ?? []).map((name) => <option key={name} value={name}>{name}</option>)}
        </select>
      </div>
      <div className="space-y-1.5">
        <Label>Inward number</Label>
        <Input value={srNo} onChange={(e) => setSrNo(e.target.value)} />
      </div>
      <div className="space-y-1.5">
        <Label>New bill date</Label>
        <Input type="date" value={billDate} onChange={(e) => setBillDate(e.target.value)} />
      </div>
      <Button type="button" disabled={busy} onClick={save}>Update bill date</Button>
    </div>
  );
}
