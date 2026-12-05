import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { HvacControlView } from "@/features/hvac/hvac-control-view";
import { hvacControlExamples as examples } from "@/features/hvac/hvac-control-view.examples";

const meta = {
  title: "HVAC/Control",
  component: HvacControlView,
  args: { ...examples.off, onOpen: fn(), onRetry: fn() },
} satisfies Meta<typeof HvacControlView>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Loading: Story = { args: examples.loading };
export const Off: Story = { args: examples.off };
export const On: Story = { args: examples.on };
export const OffLongAgo: Story = { args: examples.offLongAgo };
export const OffMissingFields: Story = { args: examples.offMissingFields };
export const Unknown: Story = { args: examples.unknown };
export const NoStatus: Story = { args: examples.noStatus };
export const NoStatusRetrying: Story = { args: examples.noStatusRetrying };
export const OnLastCheckFailed: Story = { args: examples.onLastCheckFailed };
export const SendingStart: Story = { args: examples.sendingStart };
export const ConfirmingStop: Story = { args: examples.confirmingStop };
export const ConfirmingLastCheckFailed: Story = { args: examples.confirmingLastCheckFailed };
/** Looks like On on purpose; only the screen-reader live region says "Climate control is on". */
export const ConfirmedStart: Story = { args: examples.confirmedStart };
export const UnconfirmedStart: Story = { args: examples.unconfirmedStart };
export const UnconfirmedNoThreshold: Story = { args: examples.unconfirmedNoThreshold };
export const UnconfirmedUnknown: Story = { args: examples.unconfirmedUnknown };
export const FailedStartBusy: Story = { args: examples.failedStartBusy };
