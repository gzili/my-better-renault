import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { BatteryLevelsCardView } from "@/features/battery/battery-levels-card-view";
import { batteryLevelsCardExamples as examples } from "@/features/battery/battery-levels-card-view.examples";

const meta = {
  title: "Battery/Levels card",
  component: BatteryLevelsCardView,
  args: { ...examples.unchanged, onSave: fn(), onRetry: fn() },
} satisfies Meta<typeof BatteryLevelsCardView>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Loading: Story = { args: examples.loading };
export const Unchanged: Story = { args: examples.unchanged };
export const Edited: Story = { args: examples.edited };
export const Sending: Story = { args: examples.sending };
export const Confirming: Story = { args: examples.confirming };
/** Looks like Unchanged on purpose: the car now reports the saved levels. */
export const Confirmed: Story = { args: examples.confirmed };
export const Unconfirmed: Story = { args: examples.unconfirmed };
export const Failed: Story = { args: examples.failed };
export const LastCheckFailed: Story = { args: examples.lastCheckFailed };
export const NoLevels: Story = { args: examples.noLevels };
export const NoLevelsRetrying: Story = { args: examples.noLevelsRetrying };
