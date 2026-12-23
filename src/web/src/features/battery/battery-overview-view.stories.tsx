import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { BatteryOverviewView } from "@/features/battery/battery-overview-view";
import { batteryOverviewExamples as examples } from "@/features/battery/battery-overview-view.examples";

const meta = {
  title: "Battery/Overview",
  component: BatteryOverviewView,
  args: { ...examples.loaded, onRetry: fn() },
} satisfies Meta<typeof BatteryOverviewView>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Loading: Story = { args: examples.loading };
export const Loaded: Story = { args: examples.loaded };
export const Charging: Story = { args: examples.charging };
export const ChargingNoTimeLeft: Story = { args: examples.chargingNoTimeLeft };
export const Scheduled: Story = { args: examples.scheduled };
export const WaitingForPower: Story = { args: examples.waitingForPower };
export const NotCharging: Story = { args: examples.notCharging };
export const Complete: Story = { args: examples.complete };
export const Problem: Story = { args: examples.problem };
export const Unknown: Story = { args: examples.unknown };
export const NoStatus: Story = { args: examples.noStatus };
export const NoStatusRetrying: Story = { args: examples.noStatusRetrying };
export const LastCheckFailed: Story = { args: examples.lastCheckFailed };
