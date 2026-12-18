import { createFileRoute } from "@tanstack/react-router";
import { MrnEntryForm } from "@/components/stock/MrnEntryForm";

export const Route = createFileRoute("/_app/stock/mrn/multi-po-without-indent")({
  head: () => ({ meta: [{ title: "Store Inwards with PO w/o Indent" }] }),
  component: () => <MrnEntryForm kind="withPoNoIndent" />,
});
