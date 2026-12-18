import { createFileRoute } from "@tanstack/react-router";
import { MrnEntryForm } from "@/components/stock/MrnEntryForm";

export const Route = createFileRoute("/_app/stock/mrn/multi-indent")({
  head: () => ({ meta: [{ title: "Store Inwards with Indent" }] }),
  component: () => <MrnEntryForm kind="withIndent" />,
});
