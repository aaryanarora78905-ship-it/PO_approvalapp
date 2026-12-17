import { createFileRoute } from "@tanstack/react-router";
import { MrnExplorer } from "@/components/stock/MrnExplorer";

export const Route = createFileRoute("/_app/stock/mrn/cancel")({
  head: () => ({ meta: [{ title: "MRN cancel lookup" }] }),
  component: () => (
    <MrnExplorer
      title="MRN cancel / lookup"
      description="Open an inward by SrNo to verify before cancel in ERP (frmCancelMRN). Portal cancel is not enabled."
      loadMode="standard"
      saveNote="Cancellation still runs only in ERP. This view is read-only."
    />
  ),
});