import { render, screen } from "@testing-library/react";
import { axe } from "vitest-axe";

import { HomePage } from "@/pages/home-page";

describe("HomePage", () => {
  it("renders the app heading without accessibility violations", async () => {
    const { container } = render(<HomePage />);

    expect(screen.getByRole("heading", { name: "My Better Renault" })).toBeInTheDocument();
    expect(await axe(container)).toHaveNoViolations();
  });
});
