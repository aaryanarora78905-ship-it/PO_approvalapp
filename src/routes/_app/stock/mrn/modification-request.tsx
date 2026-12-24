import { createFileRoute } from "@tanstack/react-router";
import { MrnRequestForm } from "@/components/stock/MrnRequestForm";

export const Route = createFileRoute("/_app/stock/mrn/modification-request")({
  head: () => ({ meta: [{ title: "MRN Modification Request" }] }),
  component: () => <MrnRequestForm kind="modification" />,
});
