import { useState, type ComponentType } from "react";

export type SavedProps = {
  /** Call after a successful save. The form remounts blank; `lastSaved` carries the note across. */
  onSaved: (note?: string) => void;
  lastSaved: string;
};

export function withResetOnSave<P extends object>(Form: ComponentType<P & SavedProps>) {
  function ResetOnSave(props: P) {
    const [round, setRound] = useState(0);
    const [lastSaved, setLastSaved] = useState("");
    return (
      <Form
        key={round}
        {...props}
        lastSaved={lastSaved}
        onSaved={(note) => {
          setLastSaved(note ?? "");
          setRound((value) => value + 1);
        }}
      />
    );
  }
  ResetOnSave.displayName = `ResetOnSave(${Form.displayName ?? Form.name})`;
  return ResetOnSave;
}
