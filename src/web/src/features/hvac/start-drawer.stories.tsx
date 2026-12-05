import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { StartDrawer } from "@/features/hvac/start-drawer";
import { startDrawerExamples as examples } from "@/features/hvac/start-drawer.examples";

const meta = {
  title: "HVAC/Start drawer",
  component: StartDrawer,
  args: { ...examples.default, open: true, onOpenChange: fn(), onStart: fn() },
} satisfies Meta<typeof StartDrawer>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Default: Story = {};
export const AtMinimum: Story = { args: examples.atMinimum };
export const AtMaximum: Story = { args: examples.atMaximum };
export const LowBattery: Story = { args: examples.lowBattery };
