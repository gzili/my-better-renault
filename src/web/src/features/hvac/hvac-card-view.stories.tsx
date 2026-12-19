import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { HvacCardView } from "@/features/hvac/hvac-card-view";
import { hvacCardExamples as examples } from "@/features/hvac/hvac-card-view.examples";

const meta = {
  title: "HVAC/Card",
  component: HvacCardView,
  args: { ...examples.off, onRetry: fn() },
} satisfies Meta<typeof HvacCardView>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Loading: Story = { args: examples.loading };
export const Off: Story = { args: examples.off };
export const On: Story = { args: examples.on };
export const NoStatus: Story = { args: examples.noStatus };
export const NoStatusRetrying: Story = { args: examples.noStatusRetrying };
export const OnLastCheckFailed: Story = { args: examples.onLastCheckFailed };
export const SendingStart: Story = { args: examples.sendingStart };
export const ConfirmingStop: Story = { args: examples.confirmingStop };
export const ConfirmingLastCheckFailed: Story = { args: examples.confirmingLastCheckFailed };
/** Looks like On on purpose: the state flipping is the confirmation. */
export const ConfirmedStart: Story = { args: examples.confirmedStart };
export const UnconfirmedStart: Story = { args: examples.unconfirmedStart };
export const FailedStartBusy: Story = { args: examples.failedStartBusy };
