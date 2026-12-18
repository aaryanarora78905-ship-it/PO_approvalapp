import { createFileRoute } from "@tanstack/react-router";
import { MrnEntryForm } from "@/components/stock/MrnEntryForm";

export const Route = createFileRoute("/_app/stock/mrn/jobwork")({
  head: () => ({ meta: [{ title: "Store Inwards Against Jobwork" }] }),
  component: () => <MrnEntryForm kind="jobwork" />,
});
