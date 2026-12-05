import type { ReactNode } from "react";

import { cn } from "@/lib/utils";

/** The app's single mobile-first column. Stories render inside it too, so they match the app. */
export function PageColumn({ fab = true, children }: { fab?: boolean; children: ReactNode }) {
  return (
    <main
      className={cn(
        "mx-auto flex min-h-dvh w-full max-w-[480px] flex-col gap-4 px-4 pt-6",
        // Keeps the refresh FAB from covering the last content; the FAB sits above the safe-area inset too.
        fab ? "pb-[calc(6rem+env(safe-area-inset-bottom))]" : "pb-[calc(1.5rem+env(safe-area-inset-bottom))]",
      )}
    >
      {children}
    </main>
  );
}
