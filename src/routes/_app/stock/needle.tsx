import { useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { NeedlePanel } from "@/components/plant-entry/production-panels";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/lib/auth-context";
import { walkDate } from "@/lib/test-walk";

export const Route = createFileRoute("/_app/stock/needle")({
  head: () => ({ meta: [{ title: "Needle loom" }] }),
  component: NeedlePage,
});

function NeedlePage() {
  const { user } = useAuth();
  const [company, setCompany] = useState("ZZ TEST WOVEN PVT LTD");
  const [date, setDate] = useState(walkDate());
  const [shift, setShift] = useState("A");
  return (
    <div className="space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Needle loom</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          FrmMISNeedleLoomProductionEntry. Tape is consumed and webbing rolls are produced.
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        <div className="space-y-1.5"><Label>Company</Label><Input value={company} onChange={(e) => setCompany(e.target.value)} /></div>
        <div className="space-y-1.5"><Label>Date</Label><Input type="date" value={date} onChange={(e) => setDate(e.target.value)} /></div>
        <div className="space-y-1.5"><Label>Shift</Label><Input value={shift} onChange={(e) => setShift(e.target.value)} /></div>
      </div>
      <NeedlePanel date={date} shift={shift} company={company} userName={user?.username ?? "tester"} onWalkDate={setDate} />
    </div>
  );
}
