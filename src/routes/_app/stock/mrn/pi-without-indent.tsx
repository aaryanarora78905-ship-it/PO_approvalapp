import { createFileRoute } from "@tanstack/react-router";
import { MrnEntryForm } from "@/components/stock/MrnEntryForm";

export const Route = createFileRoute("/_app/stock/mrn/pi-without-indent")({
  head: () => ({ meta: [{ title: "Store Inwards with Purchase Invoice" }] }),
  component: () => <MrnEntryForm kind="purchaseInvoice" />,
});
