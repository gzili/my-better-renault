import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { BatteryLevelsButton } from "@/features/battery/battery-levels-button";

const meta = {
  title: "Battery/Levels button",
  component: BatteryLevelsButton,
  args: { open: false, saving: false, onOpenChange: fn() },
} satisfies Meta<typeof BatteryLevelsButton>;

export default meta;
type Story = StoryObj<typeof meta>;

export const CardClosed: Story = {};
export const CardOpen: Story = { args: { open: true } };
export const Saving: Story = { args: { open: true, saving: true } };
