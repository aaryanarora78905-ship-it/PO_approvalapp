import type { ReactNode } from "react";
import { cn } from "@/lib/utils";

export function PhoneOnly({ children, className }: { children: ReactNode; className?: string }) {
  return <div className={cn("phone-only", className)}>{children}</div>;
}

export function DesktopOnly({ children, className }: { children: ReactNode; className?: string }) {
  return <div className={cn("desktop-only", className)}>{children}</div>;
}

export function PhoneStrip({ title, children }: { title: string; children: ReactNode }) {
  return (
    <article className="phone-strip">
      <p className="phone-strip-title">{title}</p>
      <div className="phone-strip-row">{children}</div>
    </article>
  );
}

export function PhoneField({
  label,
  children,
  wide,
  check,
}: {
  label: string;
  children: ReactNode;
  wide?: boolean;
  check?: boolean;
}) {
  return (
    <label className={cn("phone-field", wide && "phone-field-wide", check && "phone-field-check")}>
      <span>{label}</span>
      {children}
    </label>
  );
}

export function uniqueLabels(values: Array<string | undefined | null>) {
  return [...new Set(values.map((value) => (value ?? "").trim()).filter(Boolean))].sort();
}
