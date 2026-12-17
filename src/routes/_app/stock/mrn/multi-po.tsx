import { createFileRoute } from "@tanstack/react-router";
import { MrnExplorer } from "@/components/stock/MrnExplorer";

export const Route = createFileRoute("/_app/stock/mrn/multi-po")({
  head: () => ({ meta: [{ title: "MRN multi PO" }] }),
  component: () => (
    <MrnExplorer
      title="Multi PO"
      description="frmStoreInwardsMultiPO — search and open saved MRNs; posting follows the fixes copy."
      loadMode="standard"
    />
  ),
});