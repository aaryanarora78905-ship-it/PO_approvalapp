import { useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { NeedlePanel } from "@/components/plant-entry/production-panels";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/lib/auth-context";
import { getMrnCompanies } from "@/lib/mrn-api";
import { walkDate } from "@/lib/test-walk";

export const Route = createFileRoute("/_app/stock/needle")({
  head: () => ({ meta: [{ title: "Needle loom" }] }),
  component: NeedlePage,
});

const fieldClass = "flex h-10 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm md:h-9";

function NeedlePage() {
  const { user } = useAuth();
  const companies = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies, staleTime: 30 * 60_000 });
  const [company, setCompany] = useState("ZZ TEST WOVEN PVT LTD");
  const [date, setDate] = useState(walkDate());
  const [shift, setShift] = useState("A");
  return (
    <div className="space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Needle loom</h1>
        <p className="phone-hide-help mt-1 text-sm text-muted-foreground">
          FrmMISNeedleLoomProductionEntry. Tape is consumed and webbing rolls are produced.
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        <div className="space-y-1.5">
          <Label>Company</Label>
          <select className={fieldClass} value={company} onChange={(e) => setCompany(e.target.value)}>
            <option value="">Choose company</option>
            {(companies.data ?? []).map((name) => <option key={name}>{name}</option>)}
            {company && !(companies.data ?? []).includes(company) ? <option>{company}</option> : null}
          </select>
        </div>
        <div className="space-y-1.5"><Label>Date</Label><Input type="date" value={date} onChange={(e) => setDate(e.target.value)} /></div>
        <div className="space-y-1.5">
          <Label>Shift</Label>
          <select className={fieldClass} value={shift} onChange={(e) => setShift(e.target.value)}>
            <option>A</option>
            <option>B</option>
            <option>C</option>
          </select>
        </div>
      </div>
      <NeedlePanel date={date} shift={shift} company={company} userName={user?.username ?? "tester"} onWalkDate={setDate} />
    </div>
  );
}
