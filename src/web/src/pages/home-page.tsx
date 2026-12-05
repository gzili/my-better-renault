import { PageColumn } from "@/components/page-column";

/** Placeholder until the HVAC (M5) and battery (M8) features land. Layout only, no logic. */
export function HomePage() {
  return (
    <PageColumn>
      <h1 className="text-2xl font-semibold">My Better Renault</h1>
      <p>Climate control and battery status will appear here.</p>
    </PageColumn>
  );
}
