import { createFileRoute } from "@tanstack/react-router";
import { MrnExplorer } from "@/components/stock/MrnExplorer";

export const Route = createFileRoute("/_app/stock/mrn/multi-indent")({
  head: () => ({ meta: [{ title: "MRN multi indent" }] }),
  component: () => (
    <MrnExplorer
      title="Multi indent"
      description="frmStoreInwardsMultiIndent — godown per header; line godowns in MRNLineGodown when set."
      loadMode="standard"
    />
  ),
});