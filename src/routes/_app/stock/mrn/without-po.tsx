import { createFileRoute } from "@tanstack/react-router";
import { MrnExplorer } from "@/components/stock/MrnExplorer";

export const Route = createFileRoute("/_app/stock/mrn/without-po")({
  head: () => ({ meta: [{ title: "MRN without PO" }] }),
  component: () => (
    <MrnExplorer
      title="Without PO"
      description="frmStoreInwardsWithoutPO — loads lines where PO is No PO."
      loadMode="withoutPo"
    />
  ),
});