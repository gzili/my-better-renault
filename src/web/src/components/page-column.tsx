import type { ReactNode } from "react";

import { cn } from "@/lib/utils";

/** The app's single mobile-first column. Stories render inside it too, so they match the app. */
export function PageColumn({ fab = true, children }: { fab?: boolean; children: ReactNode }) {
  return (
    <main
      className={cn(
        "mx-auto flex min-h-dvh w-full max-w-[480px] flex-col gap-4 px-4 pt-6",
        // Keeps the refresh FAB from covering the last content.
        fab ? "pb-24" : "pb-6",
      )}
    >
      {children}
    </main>
  );
}
