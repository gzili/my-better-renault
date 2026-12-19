import type { ReactNode } from "react";

/** The car's quick actions below the hero. */
export function ActionRow({ children }: { children: ReactNode }) {
  return <div className="flex justify-center gap-3 py-2">{children}</div>;
}
