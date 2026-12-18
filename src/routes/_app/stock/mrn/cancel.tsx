import { useState } from "react";
import { createFileRoute, Link } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { cancelMrn, getMrnCompanies } from "@/lib/mrn-api";

export const Route = createFileRoute("/_app/stock/mrn/cancel")({
  head: () => ({ meta: [{ title: "Cancel MRN" }] }),
  component: CancelMrnPage,
});

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm";

function CancelMrnPage() {
  const [company, setCompany] = useState("");
  const [srNo, setSrNo] = useState("");
  const [busy, setBusy] = useState(false);
  const companiesQuery = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies });

  async function save() {
    setBusy(true);
    try {
      toast.success(await cancelMrn(srNo, company));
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
        <h1 className="text-2xl font-semibold tracking-tight">Cancel MRN</h1>
        <p className="mt-1 text-sm text-muted-foreground">frmCancelMRN. Marks the inward cancelled and takes the kilograms back off the godown.</p>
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
        <Input value={srNo} onChange={(e) => setSrNo(e.target.value)} placeholder="ZZT0001" />
      </div>
      <Button type="button" disabled={busy} onClick={save}>Cancel this MRN</Button>
    </div>
  );
}
