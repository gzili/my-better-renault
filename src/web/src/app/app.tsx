import { Navigate, Route, Routes } from "react-router";

import { BlockedScreen } from "@/app/blocked-screen";
import { useBlockedCode } from "@/app/blocked-state";
import { HomePage } from "@/pages/home-page";

export function App() {
  const blockedCode = useBlockedCode();
  if (blockedCode !== null) {
    return (
      <BlockedScreen
        code={blockedCode}
        onReload={() => {
          globalThis.location.reload();
        }}
      />
    );
  }

  return (
    <Routes>
      <Route path="/" element={<HomePage />} />
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  );
}
