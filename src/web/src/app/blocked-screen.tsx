import { CircleAlert, RotateCw } from "lucide-react";
import type { ReactNode } from "react";

import type { BlockingErrorCode } from "@/api/api-error";
import { PageColumn } from "@/components/page-column";
import { Button } from "@/components/ui/button";

// On GitHub so it opens on the phone; the fix itself happens on the Pi.
const DEPLOYMENT_GUIDE_URL = "https://github.com/gzili/my-better-renault/blob/main/docs/deployment.md";

export interface BlockedScreenProps {
  code: BlockingErrorCode;
  /** A full page load: it resets all app state and reuses the page-load fetch trigger. */
  onReload: () => void;
}

/** Replaces the whole page while a blocking error is active; only a reload leaves it. */
export function BlockedScreen({ code, onReload }: BlockedScreenProps) {
  const { heading, message } = blockedCopy(code);

  return (
    <PageColumn fab={false}>
      <div className="flex flex-1 flex-col items-center justify-center gap-4 text-center">
        <CircleAlert aria-hidden className="size-16 text-destructive" />
        <h1 className="text-2xl font-semibold">{heading}</h1>
        <p className="text-base text-balance">{message}</p>
      </div>
      <Button className="h-11 w-full text-base" onClick={onReload}>
        <RotateCw aria-hidden className="size-5" />
        Reload
      </Button>
    </PageColumn>
  );
}

function blockedCopy(code: BlockingErrorCode): { heading: string; message: ReactNode } {
  switch (code) {
    case "auth_required":
      return {
        heading: "Not logged in to Renault",
        message: (
          <>
            On the Pi, run <code className="font-mono">renault-api login</code> as the service user (see the{" "}
            <GuideLink anchor="re-login-token-expired" />
            ).
          </>
        ),
      };
    case "renault_not_configured":
      return {
        heading: "Renault not configured",
        message: (
          <>
            The server cannot read its Renault settings.{" "}
            {/* New tab, like the guide: the app stays here, ready for Reload. */}
            <a
              href="/health"
              target="_blank"
              rel="noreferrer"
              className="font-mono underline underline-offset-3"
            >
              /health
            </a>{" "}
            says why (see the <GuideLink anchor="troubleshooting" />
            ).
          </>
        ),
      };
  }
}

/** `anchor` must match a heading in docs/deployment.md. */
function GuideLink({ anchor }: { anchor: string }) {
  return (
    // New tab: the app stays on this screen, ready for Reload once the fix is done.
    <a
      href={`${DEPLOYMENT_GUIDE_URL}#${anchor}`}
      target="_blank"
      rel="noreferrer"
      className="underline underline-offset-3"
    >
      deployment guide
    </a>
  );
}
