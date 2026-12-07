import { CircleAlert } from "lucide-react";

import { checkError, type StatusView } from "@/components/status-view";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { errorCopy } from "@/lib/error-copy";

/** Shown while the latest fetch failed, also when an older status is still on screen. */
export function CheckFailedAlert({ status }: { status: StatusView<unknown> }) {
  const code = checkError(status);
  if (code === undefined) return null;
  return (
    <Alert variant="destructive">
      <CircleAlert aria-hidden />
      <AlertTitle>Last check failed</AlertTitle>
      <AlertDescription>{errorCopy(code)}</AlertDescription>
    </Alert>
  );
}
