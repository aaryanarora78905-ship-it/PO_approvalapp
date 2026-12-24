import { createFileRoute } from "@tanstack/react-router";
import { MrnRequestForm } from "@/components/stock/MrnRequestForm";

export const Route = createFileRoute("/_app/stock/mrn/cancellation-request")({
  head: () => ({ meta: [{ title: "MRN Cancellation Request" }] }),
  component: () => <MrnRequestForm kind="cancellation" />,
});
