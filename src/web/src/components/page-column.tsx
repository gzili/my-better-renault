import type { ReactNode } from "react";

/** The app's single mobile-first column. Stories render inside it too, so they match the app. */
export function PageColumn({ children }: { children: ReactNode }) {
  return (
    // pb-24 keeps the refresh FAB from covering the last content.
    <main className="mx-auto flex min-h-dvh w-full max-w-[480px] flex-col gap-4 px-4 pt-6 pb-24">
      {children}
    </main>
  );
}
