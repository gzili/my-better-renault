import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { axe } from "vitest-axe";

import { StartDrawer } from "@/features/hvac/start-drawer";
import { startDrawerExamples } from "@/features/hvac/start-drawer.examples";

type Example = keyof typeof startDrawerExamples;

function renderExample(name: Example) {
  const onOpenChange = vi.fn();
  const onStart = vi.fn();
  const result = render(
    <StartDrawer {...startDrawerExamples[name]} open onOpenChange={onOpenChange} onStart={onStart} />,
  );
  return { ...result, onOpenChange, onStart };
}

const drawer = () => screen.getByRole("dialog", { name: "Start climate control" });
const value = () => screen.getByRole("status");
const decrease = () => screen.getByRole("button", { name: "Decrease temperature" });
const increase = () => screen.getByRole("button", { name: "Increase temperature" });

describe("StartDrawer", () => {
  it.each(Object.keys(startDrawerExamples) as Example[])(
    "renders %s without accessibility violations",
    async (name) => {
      renderExample(name);
      // The drawer portals to <body>, outside the render container.
      expect(await axe(document.body)).toHaveNoViolations();
    },
  );

  it("describes what the temperature means", () => {
    renderExample("default");

    expect(drawer()).toHaveAccessibleDescription("The car heats or cools the cabin to this temperature.");
    expect(screen.getByRole("group", { name: "Temperature" })).toBeInTheDocument();
  });

  it("starts from the default temperature and steps by whole degrees", async () => {
    renderExample("default");

    expect(value()).toHaveTextContent("21 °C");
    await userEvent.click(increase());
    expect(value()).toHaveTextContent("22 °C");
    await userEvent.click(decrease());
    await userEvent.click(decrease());
    expect(value()).toHaveTextContent("20 °C");
  });

  it("stops at 18 °C", () => {
    renderExample("atMinimum");

    expect(value()).toHaveTextContent("18 °C");
    expect(decrease()).toBeDisabled();
    expect(increase()).toBeEnabled();
  });

  it("stops at 25 °C", () => {
    renderExample("atMaximum");

    expect(value()).toHaveTextContent("25 °C");
    expect(increase()).toBeDisabled();
    expect(decrease()).toBeEnabled();
  });

  it("Start sends the shown temperature and closes the drawer", async () => {
    const { onStart, onOpenChange } = renderExample("default");

    await userEvent.click(increase());
    await userEvent.click(screen.getByRole("button", { name: "Start" }));

    expect(onStart).toHaveBeenCalledExactlyOnceWith(22);
    expect(onOpenChange).toHaveBeenCalledWith(false);
  });

  it("Cancel closes the drawer without starting", async () => {
    const { onStart, onOpenChange } = renderExample("default");

    await userEvent.click(screen.getByRole("button", { name: "Cancel" }));

    expect(onOpenChange).toHaveBeenCalledWith(false);
    expect(onStart).not.toHaveBeenCalled();
  });

  describe("low-battery warning", () => {
    const WARNING =
      "Battery 12% is at or below the car's 15% limit for climate control. The car will likely refuse.";

    it("warns below the threshold and still allows Start", () => {
      renderExample("lowBattery");

      expect(screen.getByText("Low battery")).toBeInTheDocument();
      expect(screen.getByText(WARNING)).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Start" })).toBeEnabled();
    });

    it("warns at the threshold", () => {
      renderExample("atThreshold");

      expect(
        screen.getByText(
          "Battery 15% is at or below the car's 15% limit for climate control. The car will likely refuse.",
        ),
      ).toBeInTheDocument();
    });

    it.each(["default", "batteryUnknown"] satisfies Example[])("does not warn for %s", (name) => {
      renderExample(name);

      expect(screen.queryByText("Low battery")).not.toBeInTheDocument();
    });

    it("does not warn without a threshold", () => {
      render(
        <StartDrawer
          {...startDrawerExamples.lowBattery}
          socThreshold={null}
          open
          onOpenChange={vi.fn()}
          onStart={vi.fn()}
        />,
      );

      expect(screen.queryByText("Low battery")).not.toBeInTheDocument();
    });
  });
});
