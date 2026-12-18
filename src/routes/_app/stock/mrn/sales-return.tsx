import { createFileRoute } from "@tanstack/react-router";
import { MrnEntryForm } from "@/components/stock/MrnEntryForm";

export const Route = createFileRoute("/_app/stock/mrn/sales-return")({
  head: () => ({ meta: [{ title: "Store Inwards for Sales Return" }] }),
  component: () => <MrnEntryForm kind="salesReturn" />,
});
