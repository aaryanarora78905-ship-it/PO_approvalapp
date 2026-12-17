import { createFileRoute } from "@tanstack/react-router";
import { MrnExplorer } from "@/components/stock/MrnExplorer";

export const Route = createFileRoute("/_app/stock/mrn/roll-inward")({
  head: () => ({ meta: [{ title: "Roll inward MRN" }] }),
  component: () => (
    <MrnExplorer
      title="Roll inward (internal)"
      description="FrmRollInwardsInternal — roll material MRNs; detail uses store inward lines until roll-specific filters are added."
      loadMode="standard"
    />
  ),
});