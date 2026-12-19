import { render, screen } from "@testing-library/react";
import { axe } from "vitest-axe";

import { CommandAlert } from "@/commands/command-alert";
import type { CommandPhase } from "@/commands/command-phase";

const UNCONFIRMED =
  "Not confirmed by the carRenault accepted the command, but the car hasn't reported back within 60 s. The status shown may be out of date — refresh to check.";

const failedTitle = (command: string) => `${command} failed`;

describe("CommandAlert", () => {
  it("titles a failed command by the command and shows the error's copy", async () => {
    const { container } = render(
      <CommandAlert phase={{ kind: "failed", command: "Save", code: "busy" }} failedTitle={failedTitle} />,
    );

    expect(screen.getByRole("alert")).toHaveTextContent(
      "Save failedThe server is busy with another request.",
    );
    expect(await axe(container)).toHaveNoViolations();
  });

  it("warns about an unconfirmed command, with the hint when there is one", () => {
    const phase = { kind: "unconfirmed", command: "Save" } as const;
    const { rerender } = render(<CommandAlert phase={phase} failedTitle={failedTitle} />);
    expect(screen.getByRole("alert").textContent).toBe(UNCONFIRMED);

    rerender(<CommandAlert phase={phase} failedTitle={failedTitle} unconfirmedHint="A reason." />);
    expect(screen.getByRole("alert").textContent).toBe(`${UNCONFIRMED} A reason.`);
  });

  it.each<CommandPhase<string>>([
    { kind: "idle" },
    { kind: "sending", command: "Save" },
    { kind: "confirming", command: "Save" },
    { kind: "confirmed", command: "Save" },
  ])("renders nothing while $kind", (phase) => {
    const { container } = render(<CommandAlert phase={phase} failedTitle={failedTitle} />);

    expect(container).toBeEmptyDOMElement();
  });
});
