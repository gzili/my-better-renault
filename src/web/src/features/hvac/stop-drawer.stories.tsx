import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { StopDrawer } from "@/features/hvac/stop-drawer";

const meta = {
  title: "HVAC/Stop drawer",
  component: StopDrawer,
  args: { open: true, onOpenChange: fn(), onStop: fn() },
} satisfies Meta<typeof StopDrawer>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Default: Story = {};
