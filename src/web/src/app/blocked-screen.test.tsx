import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import type { BlockingErrorCode } from "@/api/api-error";
import { BlockedScreen } from "@/app/blocked-screen";

const GUIDE = "https://github.com/gzili/my-better-renault/blob/main/docs/deployment.md";

function renderScreen(code: BlockingErrorCode) {
  const onReload = vi.fn();
  const { container } = render(<BlockedScreen code={code} onReload={onReload} />);
  return { container, onReload };
}

describe("BlockedScreen", () => {
  it.each<BlockingErrorCode>(["auth_required", "renault_not_configured"])(
    "renders %s without accessibility violations",
    async (code) => {
      const { container } = renderScreen(code);

      expect(await axe(container)).toHaveNoViolations();
    },
  );

  it.each<{ code: BlockingErrorCode; heading: string; message: string; anchor: string }>([
    {
      code: "auth_required",
      heading: "Not logged in to Renault",
      message: "On the Pi, run renault-api login as the service user (see the deployment guide).",
      anchor: "re-login-token-expired",
    },
    {
      code: "renault_not_configured",
      heading: "Renault not configured",
      message: "The server cannot read its Renault settings. /health says why (see the deployment guide).",
      anchor: "troubleshooting",
    },
  ])(
    "$code: names the problem and links to its fix in the deployment guide",
    ({ code, heading, message, anchor }) => {
      renderScreen(code);

      expect(screen.getByRole("heading", { level: 1, name: heading })).toBeInTheDocument();
      expect(
        screen.getByText((_, element) => element?.tagName === "P" && element.textContent === message),
      ).toBeInTheDocument();

      const link = screen.getByRole("link", { name: "deployment guide" });
      expect(link).toHaveAttribute("href", `${GUIDE}#${anchor}`);
      // A new tab keeps the app on this screen, ready for Reload.
      expect(link).toHaveAttribute("target", "_blank");
    },
  );

  it("renault_not_configured: links to /health, which names the reason", () => {
    renderScreen("renault_not_configured");

    const link = screen.getByRole("link", { name: "/health" });
    // Same origin: it is the server that cannot read its settings.
    expect(link).toHaveAttribute("href", "/health");
    expect(link).toHaveAttribute("target", "_blank");
  });

  it("Reload reloads", async () => {
    const { onReload } = renderScreen("auth_required");

    await userEvent.click(screen.getByRole("button", { name: "Reload" }));

    expect(onReload).toHaveBeenCalledOnce();
  });
});
