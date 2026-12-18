import { createFileRoute } from "@tanstack/react-router";
import { MrnEntryForm } from "@/components/stock/MrnEntryForm";

export const Route = createFileRoute("/_app/stock/mrn/without-po")({
  head: () => ({ meta: [{ title: "Store Inwards without PO" }] }),
  component: () => <MrnEntryForm kind="withoutPo" />,
});
