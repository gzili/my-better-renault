import { render, screen } from "@testing-library/react";
import { axe } from "vitest-axe";

import { StatusFooter, type StatusFooterProps } from "@/components/status-footer";

const NOW = new Date("2026-12-01T07:00:00Z");
const secondsAgo = (seconds: number) => new Date(NOW.getTime() - seconds * 1000);

const loaded = (lastUpdateTime: string): StatusFooterProps["status"] => ({
  kind: "loaded",
  status: { lastUpdateTime },
  checkedAt: secondsAgo(6 * 60),
});

describe("StatusFooter", () => {
  it("shows the car's report time and the last successful check", async () => {
    const { container } = render(
      <StatusFooter status={loaded(secondsAgo(4 * 60).toISOString())} now={NOW} />,
    );

    expect(screen.getByText("Last reported 4 minutes ago")).toBeInTheDocument();
    expect(screen.getByText("Checked 6 minutes ago")).toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });

  it("shows both times on one line in the inline layout", async () => {
    const { container } = render(
      <StatusFooter status={loaded(secondsAgo(4 * 60).toISOString())} now={NOW} layout="inline" />,
    );

    expect(screen.getByRole("paragraph")).toHaveTextContent("Reported 4 minutes ago · Checked 6 minutes ago");
    expect(await axe(container)).toHaveNoViolations();
  });

  it("shows no times while loading", () => {
    const { container } = render(<StatusFooter status={{ kind: "loading" }} now={NOW} />);

    expect(container).not.toBeEmptyDOMElement();
    expect(screen.queryByText(/Checked/)).not.toBeInTheDocument();
  });

  it("renders nothing when there is no status", () => {
    const { container } = render(
      <StatusFooter status={{ kind: "error", code: "busy", retrying: false }} now={NOW} />,
    );

    expect(container).toBeEmptyDOMElement();
  });
});
