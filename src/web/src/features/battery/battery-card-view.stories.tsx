import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { BatteryCardView } from "@/features/battery/battery-card-view";
import { batteryCardExamples as examples } from "@/features/battery/battery-card-view.examples";

const meta = {
  title: "Battery/Card",
  component: BatteryCardView,
  args: { ...examples.loaded, onRetry: fn() },
} satisfies Meta<typeof BatteryCardView>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Loading: Story = { args: examples.loading };
export const Loaded: Story = { args: examples.loaded };
export const MissingValues: Story = { args: examples.missingValues };
export const MissingTimestamp: Story = { args: examples.missingTimestamp };
export const NoStatus: Story = { args: examples.noStatus };
export const NoStatusRetrying: Story = { args: examples.noStatusRetrying };
export const LastCheckFailed: Story = { args: examples.lastCheckFailed };
