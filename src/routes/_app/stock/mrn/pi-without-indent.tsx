import { createFileRoute } from "@tanstack/react-router";
import { MrnExplorer } from "@/components/stock/MrnExplorer";

export const Route = createFileRoute("/_app/stock/mrn/pi-without-indent")({
  head: () => ({ meta: [{ title: "MRN PI — PO Portal" }] }),
  component: () => (
    <MrnExplorer
      title="PI — multi PO without indent"
      description="Import store inward (MRNGodown_Fixes frmStoreInwardsMultiPIwithoutIndent). View godown and lines before save is enabled in the portal."
      loadMode="standard"
    />
  ),
});