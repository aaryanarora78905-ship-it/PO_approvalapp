import { createFileRoute } from "@tanstack/react-router";
import { MrnEntryForm } from "@/components/stock/MrnEntryForm";

export const Route = createFileRoute("/_app/stock/mrn/multi-po")({
  head: () => ({ meta: [{ title: "Store Inwards with PO" }] }),
  component: () => <MrnEntryForm kind="withPo" />,
});
