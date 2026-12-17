import { createFileRoute } from "@tanstack/react-router";
import { MrnExplorer } from "@/components/stock/MrnExplorer";

export const Route = createFileRoute("/_app/stock/mrn/multi-po-without-indent")({
  head: () => ({ meta: [{ title: "MRN multi PO w/o indent" }] }),
  component: () => (
    <MrnExplorer
      title="Multi PO without indent"
      description="frmStoreInwardsMultiPOwithoutIndent — same godown and MRNLineGodown rules as the fixes copy."
      loadMode="standard"
    />
  ),
});