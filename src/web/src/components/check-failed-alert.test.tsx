import { render, screen } from "@testing-library/react";
import { axe } from "vitest-axe";

import { CheckFailedAlert } from "@/components/check-failed-alert";

const checkedAt = new Date("2026-12-01T07:00:00Z");

describe("CheckFailedAlert", () => {
  it("reports a failed first load with the error's copy", async () => {
    const { container } = render(
      <CheckFailedAlert status={{ kind: "error", code: "busy", retrying: false }} />,
    );

    expect(screen.getByRole("alert")).toHaveTextContent(
      "Last check failedThe server is busy with another request.",
    );
    expect(await axe(container)).toHaveNoViolations();
  });

  it("reports a failed refresh while the older status stays on screen", () => {
    render(<CheckFailedAlert status={{ kind: "loaded", status: {}, checkedAt, refreshError: "network" }} />);

    expect(screen.getByRole("alert")).toHaveTextContent("Last check failedCouldn't reach the server.");
  });

  it.each([
    ["loading", { kind: "loading" }],
    ["a successful check", { kind: "loaded", status: {}, checkedAt }],
  ] as const)("renders nothing for %s", (_, status) => {
    const { container } = render(<CheckFailedAlert status={status} />);

    expect(container).toBeEmptyDOMElement();
  });
});
